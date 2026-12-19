using Autodesk.Revit.DB;
using BimContour.Revit.PanelToWall.Localization;
using BimContour.Revit.PanelToWall.Models;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.PanelToWall.Services;

/// <summary>
///     The Revit half of the module: reads the selection into curtain wall rows and replaces the
///     bottom row of each ready curtain wall with walls in a separate named transaction. Must run on
///     the Revit thread.
/// </summary>
/// <remarks>
///     <para>
///         For each curtain wall the operation is the sequence proven on the live model:
///         raise the wall base by the panel height; move the U grid lines back so the upper rows stay
///         in place; delete the stale border mullions; remove the bottom U grid line (Revit refuses
///         to commit a manually placed grid line on the wall edge, and removing it also deletes the
///         glazing wall-panels and placeholder panels of the row above); recreate the glazing
///         wall-panels on the merged cells with <see cref="CurtainGrid.ChangePanelType" /> and copy
///         their project parameters; create the replacement walls with the new wall type.
///     </para>
///     <para>
///         A curtain wall is committed in its own transaction, so a failure on one row does not stop
///         or roll back the other rows. Warnings raised by Revit while the grid is rebuilt are
///         suppressed by <see cref="CurtainWallFailurePreprocessor" />; real errors roll back that
///         curtain wall only.
///     </para>
/// </remarks>
public sealed class PanelToWallService
{
    private const double MmPerFoot = 304.8;

    private readonly JsonSettingsStore<AppSettings> _settingsStore;
    private readonly ILogger<PanelToWallService> _logger;
    private readonly PanelToWallPlanner _planner = new();

    /// <summary>Creates the service.</summary>
    /// <param name="settingsStore">The persisted module settings.</param>
    /// <param name="logger">Diagnostics sink.</param>
    public PanelToWallService(JsonSettingsStore<AppSettings> settingsStore, ILogger<PanelToWallService> logger)
    {
        _settingsStore = settingsStore;
        _logger = logger;
    }

    private static double Mm(double feet) => feet * MmPerFoot;

    private static double Feet(double millimetres) => millimetres / MmPerFoot;

    private sealed class HostSelection
    {
        public required Wall Host { get; init; }
        public bool SelectedByWall { get; set; }
        public List<long> SelectedPanelIds { get; } = new();
    }

    /// <summary>
    ///     Captures curtain walls and their bottom-row panels from the given selection. Selected
    ///     elements that are neither a curtain wall nor a panel hosted by one are skipped and counted
    ///     in <see cref="PanelToWallSelection.IgnoredElementCount" />; the rows are ordered by host id.
    /// </summary>
    /// <param name="document">The active document.</param>
    /// <param name="selectedIds">The element ids of the current model selection.</param>
    /// <param name="progress">Optional progress sink (message, processed, total); called on the Revit thread.</param>
    public PanelToWallSelection ReadSelection(
        Document document,
        ICollection<ElementId> selectedIds,
        Action<string, int, int>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (selectedIds is null) throw new ArgumentNullException(nameof(selectedIds));

        _planner.BeginScope();
        var settings = LoadSettings();
        var selections = new Dictionary<long, HostSelection>();
        var ignored = 0;
        var selectedTotal = selectedIds.Count;
        var selectedIndex = 0;

        foreach (var elementId in selectedIds)
        {
            selectedIndex++;
            if (selectedTotal > 0) progress?.Invoke(PanelToWallText.ProgressReadingText, selectedIndex, selectedTotal);
            if (elementId is null) continue;

            Element? element;
            try
            {
                element = document.GetElement(elementId);
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "PanelToWall: не удалось прочитать выбранный элемент {Id}.", elementId);
                ignored++;
                continue;
            }

            if (element is Panel panel)
            {
                Wall? host = null;
                try
                {
                    host = (panel.Host as Wall);
                }
                catch (Exception exception)
                {
                    _logger.LogDebug(exception, "PanelToWall: не удалось прочитать хозяина панели {Id}.", elementId);
                }

                if (host is null || host.CurtainGrid is null)
                {
                    ignored++;
                    continue;
                }

                AddSelection(selections, host, selectedByWall: false, panelId: panel.Id.ToLong());
            }
            else if (element is Wall wall && wall.CurtainGrid is not null)
            {
                AddSelection(selections, wall, selectedByWall: true, panelId: 0);
            }
            else
            {
                ignored++;
            }
        }

        var rows = new List<PanelToWallRow>(selections.Count);
        var orderedSelections = selections.Values.OrderBy(item => item.Host.Id.ToLong()).ToList();
        var rowTotal = orderedSelections.Count;
        for (var index = 0; index < orderedSelections.Count; index++)
        {
            var selection = orderedSelections[index];
            progress?.Invoke(PanelToWallText.ProgressCurtainWallText(selection.Host.Id.ToLong()), index, rowTotal);
            rows.Add(BuildRow(document, selection, settings));
        }

        if (rowTotal > 0) progress?.Invoke(PanelToWallText.ProgressDoneText, rowTotal, rowTotal);

        return new PanelToWallSelection(
            rows,
            selectedIds.Count,
            ignored,
            DocumentIdentity.Key(document) ?? string.Empty);
    }

    /// <summary>
    ///     Replaces the bottom row of every ready row's curtain wall in one transaction. Each curtain
    ///     wall is applied in its own sub-transaction: a failure rolls that sub-transaction back and
    ///     the row is marked as an error, while the remaining rows continue. The whole run is
    ///     committed once at the end, so Ctrl+Z undoes the entire run.
    /// </summary>
    /// <param name="document">The document the rows were captured from.</param>
    /// <param name="rows">The rows to process; only <see cref="PanelToWallRowStatus.Ready" /> rows are attempted.</param>
    /// <param name="progress">Optional progress sink (message, processed, total); called on the Revit thread.</param>
    public PanelToWallResult Execute(
        Document document,
        IReadOnlyList<PanelToWallRow> rows,
        Action<string, int, int>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (rows is null) throw new ArgumentNullException(nameof(rows));

        if (document.IsReadOnly) return new PanelToWallResult(PanelToWallIssue.ReadOnlyDocument);

        _planner.BeginScope();
        var settings = LoadSettings();
        var pending = rows.Where(row => row.Status == PanelToWallRowStatus.Ready).ToList();
        var total = pending.Count;
        var processed = 0;
        progress?.Invoke(PanelToWallText.ProgressPreparingText, 0, total);

        // Workset checkout is not transactional: do it for the whole batch before the transaction
        // starts. Hosts whose workset cannot be checked out are skipped; the rest goes into the
        // single transaction.
        var eligible = new List<PanelToWallRow>(pending.Count);
        foreach (var row in pending)
        {
            var host = FindWall(document, row.HostId);
            if (host is null)
            {
                row.Status = PanelToWallRowStatus.NotFound;
                processed++;
                progress?.Invoke(PanelToWallText.ProgressCurtainWallText(row.HostId), processed, total);
                continue;
            }

            var checkoutError = TryCheckoutHostWorksets(document, host);
            if (checkoutError is not null)
            {
                row.Status = PanelToWallRowStatus.WorksetNotEditable;
                row.Detail = checkoutError;
                processed++;
                progress?.Invoke(PanelToWallText.ProgressCurtainWallText(row.HostId), processed, total);
                continue;
            }

            if (!IsWorksetEditable(document, host))
            {
                row.Status = PanelToWallRowStatus.WorksetNotEditable;
                processed++;
                progress?.Invoke(PanelToWallText.ProgressCurtainWallText(row.HostId), processed, total);
                continue;
            }

            eligible.Add(row);
        }

        if (eligible.Count == 0)
        {
            progress?.Invoke(PanelToWallText.ProgressDoneText, processed, total);
            return new PanelToWallResult(PanelToWallIssue.None);
        }

        var failures = new CurtainWallFailurePreprocessor();
        var transaction = new Transaction(
            document,
            PanelToWallConstants.TransactionNamePrefix + " — все витражи (" + eligible.Count + ")");
        try
        {
            transaction.Start();
            var options = transaction.GetFailureHandlingOptions();
            options.SetFailuresPreprocessor(failures);
            options.SetDelayedMiniWarnings(false);
            options.SetForcedModalHandling(false);
            options.SetClearAfterRollback(true);
            transaction.SetFailureHandlingOptions(options);

            var committedRows = new List<(PanelToWallRow Row, string Detail)>(eligible.Count);
            foreach (var row in eligible)
            {
                progress?.Invoke(PanelToWallText.ProgressCurtainWallText(row.HostId), processed, total);
                row.Detail = string.Empty;
                var host = FindWall(document, row.HostId);
                if (host is null)
                {
                    row.Status = PanelToWallRowStatus.NotFound;
                    processed++;
                    progress?.Invoke(PanelToWallText.ProgressCurtainWallText(row.HostId), processed, total);
                    continue;
                }

                var plan = _planner.TryCreate(document, host, row.SelectedPanelIds, row.SelectedByWall, settings, out var issue);
                if (plan is null)
                {
                    row.Status = PanelToWallRowStatus.Error;
                    row.Detail = issue;
                    processed++;
                    progress?.Invoke(PanelToWallText.ProgressCurtainWallText(row.HostId), processed, total);
                    continue;
                }

                using var subTransaction = new SubTransaction(document);
                try
                {
                    subTransaction.Start();
                    var detail = ApplyPlan(document, plan, settings, transaction);
                    var subStatus = subTransaction.Commit();
                    if (subStatus != TransactionStatus.Committed)
                        throw new InvalidOperationException("Операция витража не зафиксирована во внутренней транзакции.");

                    committedRows.Add((row, detail));
                }
                catch (Exception exception)
                {
                    try
                    {
                        if (subTransaction.GetStatus() == TransactionStatus.Started) subTransaction.RollBack();
                    }
                    catch (Exception)
                    {
                        // Внутренняя транзакция уже закрыта Revit.
                    }

                    _logger.LogError(exception, "PanelToWall: витраж {HostId} пропущен из-за ошибки.", row.HostId);
                    row.Status = PanelToWallRowStatus.Error;
                    row.Detail = exception.Message;

                    // The type may have been created in this sub-transaction and rolled back with it;
                    // drop it from the planning cache so the next curtain wall re-resolves it.
                    if (plan.WallType.ExistingTypeId is null)
                        _planner.ForgetWallType(plan.WallType.TypeName);
                }

                processed++;
                progress?.Invoke(PanelToWallText.ProgressCurtainWallText(row.HostId), processed, total);
            }

            var status = transaction.Commit();
            if (status == TransactionStatus.Committed)
            {
                foreach (var (row, detail) in committedRows)
                {
                    row.Status = PanelToWallRowStatus.Done;
                    row.Detail = detail;
                }

                if (failures.Warnings.Count > 0)
                {
                    _logger.LogInformation(
                        "PanelToWall: витражей {Count} — предупреждений Revit подавлено: {Warnings}.",
                        eligible.Count,
                        string.Join(" | ", failures.Warnings));
                }
            }
            else
            {
                var detail = PanelToWallText.TransactionFailedText;
                if (failures.Errors.Count > 0) detail += " " + string.Join(" | ", failures.Errors);
                foreach (var row in eligible)
                {
                    row.Status = PanelToWallRowStatus.Error;
                    row.Detail = detail;
                }

                _logger.LogWarning(
                    "PanelToWall: общая транзакция откатана; витражей затронуто: {Count}. {Detail}",
                    eligible.Count,
                    detail);
            }
        }
        catch (Exception exception)
        {
            try
            {
                if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
            }
            catch (Exception)
            {
                // Транзакция уже закрыта Revit.
            }

            foreach (var row in eligible)
            {
                row.Status = PanelToWallRowStatus.Error;
                row.Detail = exception.Message;
            }

            _logger.LogError(exception, "PanelToWall: общая транзакция не выполнена — витражи пропущены.");
        }
        finally
        {
            transaction.Dispose();
        }

        progress?.Invoke(PanelToWallText.ProgressDoneText, processed, total);
        return new PanelToWallResult(PanelToWallIssue.None);
    }
    private AppSettings LoadSettings()
    {
        try
        {
            return _settingsStore.Load() ?? new AppSettings();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "PanelToWall: не удалось загрузить настройки — используются значения по умолчанию.");
            return new AppSettings();
        }
    }

    private static void AddSelection(Dictionary<long, HostSelection> selections, Wall host, bool selectedByWall, long panelId)
    {
        var hostId = host.Id.ToLong();
        if (!selections.TryGetValue(hostId, out var selection))
        {
            selection = new HostSelection { Host = host };
            selections[hostId] = selection;
        }

        if (selectedByWall) selection.SelectedByWall = true;
        if (panelId > 0 && !selection.SelectedPanelIds.Contains(panelId)) selection.SelectedPanelIds.Add(panelId);
    }

    private PanelToWallRow BuildRow(Document document, HostSelection selection, AppSettings settings)
    {
        var host = selection.Host;
        var bottomPanels = GetBottomPanels(document, host);
        var panelIds = bottomPanels.Select(panel => panel.Id.ToLong()).ToList();
        var typeNames = bottomPanels
            .Select(panel => ReadTypeName(document, panel))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var levelName = ReadLevelName(document, host);
        var worksetName = ReadWorksetName(document, host);

        var plan = _planner.TryCreate(
            document,
            host,
            selection.SelectedPanelIds,
            selection.SelectedByWall,
            settings,
            out var issue,
            knownBottomPanels: bottomPanels);
        var row = new PanelToWallRow(
            host.Id.ToLong(),
            panelIds,
            string.Join(", ", typeNames),
            levelName,
            worksetName,
            selection.SelectedByWall,
            selection.SelectedPanelIds.ToArray())
        {
            Status = plan is not null ? PanelToWallRowStatus.Ready : PanelToWallRowStatus.Skipped,
            Detail = plan is not null ? string.Empty : issue
        };
        return row;
    }

    private static List<Panel> GetBottomPanels(Document document, Wall host)
    {
        var result = new List<Panel>();
        if (host.CurtainGrid is null) return result;

        try
        {
            foreach (var panelId in host.CurtainGrid.GetPanelIds())
            {
                if (document.GetElement(panelId) is not Panel panel) continue;

                var u = ElementId.InvalidElementId;
                var v = ElementId.InvalidElementId;
                panel.GetRefGridLines(ref u, ref v);
                if (u == ElementId.InvalidElementId) result.Add(panel);
            }
        }
        catch (Exception)
        {
            // Нечитаемая сетка: строка всё равно будет создана, планировщик объяснит причину.
        }

        result.Sort((left, right) => left.Id.ToLong().CompareTo(right.Id.ToLong()));
        return result;
    }

    private static string ReadTypeName(Document document, Element element)
    {
        try
        {
            return document.GetElement(element.GetTypeId())?.Name?.Trim() ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static string ReadLevelName(Document document, Element element)
    {
        try
        {
            return element.LevelId is { } levelId && levelId != ElementId.InvalidElementId
                ? (document.GetElement(levelId) as Level)?.Name ?? string.Empty
                : string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private string? TryCheckoutHostWorksets(Document document, Wall host)
    {
        if (!document.IsWorkshared || document.IsDetached) return null;

        var worksetTable = document.GetWorksetTable();
        var worksetsToCheckout = new HashSet<WorksetId>();
        void Add(Element element)
        {
            var worksetId = ReadWorksetId(element);
            if (worksetId == WorksetId.InvalidWorksetId) return;
            try
            {
                var workset = worksetTable.GetWorkset(worksetId);
                if (workset is not null && !workset.IsEditable) worksetsToCheckout.Add(worksetId);
            }
            catch (Exception)
            {
                // Нечитаемый набор отметит проверка после выкупа.
            }
        }

        Add(host);
        foreach (var dependentId in host.GetDependentElements(null))
        {
            var dependent = document.GetElement(dependentId);
            if (dependent is not null) Add(dependent);
        }

        if (worksetsToCheckout.Count == 0) return null;

        try
        {
            WorksharingUtils.CheckoutWorksets(document, worksetsToCheckout.ToList());
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "PanelToWall: не удалось выкупить рабочие наборы перед заменой.");
            return PanelToWallText.WorksetCheckoutFailedText(exception.Message);
        }

        foreach (var worksetId in worksetsToCheckout)
        {
            try
            {
                var workset = worksetTable.GetWorkset(worksetId);
                if (workset is null || !workset.IsEditable)
                    return PanelToWallText.WorksetCheckoutFailedText(string.Empty);
            }
            catch (Exception)
            {
                return PanelToWallText.WorksetCheckoutFailedText(string.Empty);
            }
        }

        return null;
    }

    private static bool IsWorksetEditable(Document document, Element element)
    {
        if (!document.IsWorkshared || document.IsDetached) return true;

        var worksetId = ReadWorksetId(element);
        if (worksetId == WorksetId.InvalidWorksetId) return true;

        try
        {
            var workset = document.GetWorksetTable().GetWorkset(worksetId);
            return workset is null || workset.IsEditable;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static WorksetId ReadWorksetId(Element element)
    {
        try
        {
            return element.WorksetId ?? WorksetId.InvalidWorksetId;
        }
        catch (Exception)
        {
            return WorksetId.InvalidWorksetId;
        }
    }

    private static string ReadWorksetName(Document document, Element element)
    {
        if (!document.IsWorkshared || document.IsDetached) return string.Empty;

        var worksetId = ReadWorksetId(element);
        if (worksetId == WorksetId.InvalidWorksetId) return string.Empty;

        try
        {
            return document.GetWorksetTable().GetWorkset(worksetId)?.Name ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static Wall? FindWall(Document document, long hostId)
    {
        if (hostId <= 0) return null;

        try
        {
            return document.GetElement(hostId.ToElementId()) as Wall;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private string ApplyPlan(
        Document document,
        PanelToWallPlan plan,
        AppSettings settings,
        Transaction? sharedTransaction = null)
    {
        var host = plan.Host;
        var grid = host.CurtainGrid ?? throw new InvalidOperationException(PanelToWallText.NoLevelOrGridText);
        var failures = new CurtainWallFailurePreprocessor();
        var transactionName = PanelToWallConstants.TransactionNamePrefix + " " + plan.Host.Id.ToLong();
        var ownsTransaction = sharedTransaction is null;
        var transaction = sharedTransaction ?? new Transaction(document, transactionName);
        try
        {
            if (ownsTransaction)
            {
                transaction.Start();
                var options = transaction.GetFailureHandlingOptions();
                options.SetFailuresPreprocessor(failures);
                options.SetDelayedMiniWarnings(false);
                options.SetForcedModalHandling(false);
                options.SetClearAfterRollback(true);
                transaction.SetFailureHandlingOptions(options);
            }

            if (settings.UngroupGroups) UngroupPlanGroups(document, plan);

            var wallType = EnsureWallType(document, plan.WallType, out var typeCreated);

            var baseOffset = host.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET)
                             ?? throw new InvalidOperationException("У витража нет параметра «Смещение снизу».");
            baseOffset.Set(baseOffset.AsDouble() + plan.Delta);
            document.Regenerate();

            for (var index = 0; index < plan.ULineIds.Count; index++)
            {
                var move = index == 0 ? plan.Delta + plan.Gap : plan.Delta;
                ElementTransformUtils.MoveElement(document, plan.ULineIds[index], new XYZ(0, 0, -move));
            }

            document.Regenerate();

            CleanupStaleMullions(document, grid, plan, settings);
            document.Regenerate();

            // The bottom U line now lies on the wall base; Revit refuses to commit it there and
            // deletes the row-above placeholders and glazing wall-panels together with it.
            document.Delete(plan.ULineIds[0]);
            document.Regenerate();

            var recreatedPanels = new List<Wall>(plan.Columns.Count);
            foreach (var column in plan.Columns)
            {
                var panel = document.GetElement(column.PanelId.ToElementId()) as Panel
                            ?? throw new InvalidOperationException("Панель нижнего ряда не найдена после удаления линии сетки.");
                var changed = grid.ChangePanelType(panel, column.AboveWallType);
                if (changed is not Wall recreated)
                    throw new InvalidOperationException("Не удалось пересоздать стену-панель над нижним рядом.");

                PanelToWallParameters.Apply(recreated, column.AboveWallParameters);
                recreatedPanels.Add(recreated);
            }

            document.Regenerate();
            CleanupStaleMullions(document, grid, plan, settings);

            var activeWorkset = document.GetWorksetTable().GetActiveWorksetId();
            document.GetWorksetTable().SetActiveWorksetId(plan.HostWorksetId);
            var newWalls = new List<Wall>(plan.Columns.Count);
            try
            {
                foreach (var column in plan.Columns)
                {
                    var line = CreateWallLine(plan, column);
                    var wall = Wall.Create(
                        document,
                        line,
                        wallType.Id,
                        host.LevelId,
                        plan.Delta,
                        plan.RowBaseZ - plan.LevelElevation,
                        false,
                        false);
                    newWalls.Add(wall);
                }

                for (var index = 0; index < newWalls.Count; index++)
                {
                    PanelToWallParameters.Apply(newWalls[index], plan.Columns[index].PanelParameters);
                    SetIfcExportAs(newWalls[index], settings.IfcExportAs);
                }
            }
            finally
            {
                document.GetWorksetTable().SetActiveWorksetId(activeWorkset);
            }

            document.Regenerate();
            ValidatePlanResult(document, plan, newWalls, recreatedPanels, settings);

            if (ownsTransaction)
            {
                var status = transaction.Commit();
                if (status != TransactionStatus.Committed)
                {
                    var detail = PanelToWallText.TransactionFailedText;
                    if (failures.Errors.Count > 0) detail += " " + string.Join(" | ", failures.Errors);
                    throw new InvalidOperationException(detail);
                }

                if (failures.Warnings.Count > 0)
                {
                    _logger.LogInformation(
                        "PanelToWall: витраж {HostId} — предупреждений Revit подавлено: {Count}; {Warnings}.",
                        plan.Host.Id.ToLong(),
                        failures.Warnings.Count,
                        string.Join(" | ", failures.Warnings));
                }
            }

            // The new wall type is committed now (or is part of the caller's running batch
            // transaction); add it to the planning cache so the next curtain wall of this run
            // reuses it instead of duplicating it.
            _planner.RegisterWallType(wallType);
            _logger.LogInformation(
                "PanelToWall: витраж {HostId} — тип стены «{TypeName}» {TypeAction}.",
                plan.Host.Id.ToLong(),
                wallType.Name,
                typeCreated ? "создан" : "переиспользован");
            return PanelToWallText.ActionDoneText(Mm(plan.Delta), newWalls.Count, recreatedPanels.Count);
        }
        catch (Exception exception)
        {
            if (ownsTransaction)
            {
                if (failures.Errors.Count > 0)
                    _logger.LogWarning(
                        "PanelToWall: витраж {HostId} — ошибки Revit: {Errors}.",
                        plan.Host.Id.ToLong(),
                        string.Join(" | ", failures.Errors));

                Rollback(transaction);
                if (exception is InvalidOperationException) throw;
                throw new InvalidOperationException(exception.Message, exception);
            }

            throw;
        }
        finally
        {
            if (ownsTransaction) transaction.Dispose();
        }
    }

    private static void Rollback(Transaction transaction)
    {
        try
        {
            if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
        }
        catch (Exception)
        {
            // Транзакция может быть уже закрыта Revit; ошибку сообщает вызывающий код.
        }
    }

    /// <summary>
    ///     Ungroups every group instance that contains the curtain wall or one of its dependent
    ///     elements (panels, mullions, wall-panels, windows). Called inside the row transaction, so a
    ///     failure rolls the ungrouping back together with the failed replacement.
    /// </summary>
    private void UngroupPlanGroups(Document document, PanelToWallPlan plan)
    {
        var host = plan.Host;
        var ungrouped = new List<long>();

        // Nested groups: after ungrouping one level the element may still belong to a parent group.
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var groupIds = new HashSet<ElementId>();
            var seen = new HashSet<ElementId>();

            void Collect(Element? element)
            {
                if (element is null || !seen.Add(element.Id)) return;

                var groupId = element.GroupId;
                if (groupId is not null && groupId != ElementId.InvalidElementId) groupIds.Add(groupId);
            }

            Collect(host);
            foreach (var dependentId in host.GetDependentElements(null)) Collect(document.GetElement(dependentId));

            var groups = new List<Group>();
            foreach (var groupId in groupIds)
            {
                if (document.GetElement(groupId) is Group group) groups.Add(group);
            }

            if (groups.Count == 0) break;

            foreach (var group in groups)
            {
                group.UngroupMembers();
                ungrouped.Add(group.Id.ToLong());
            }

            document.Regenerate();
        }

        var hostGroupId = host.GroupId;
        if (hostGroupId is not null && hostGroupId != ElementId.InvalidElementId)
            throw new InvalidOperationException("Не удалось разгруппировать витраж — он всё ещё входит в группу.");

        if (ungrouped.Count > 0)
        {
            _logger.LogInformation(
                "PanelToWall: витраж {HostId} — разгруппировано групп: {Count} ({Groups}).",
                plan.Host.Id.ToLong(),
                ungrouped.Count,
                string.Join(", ", ungrouped));
        }
    }

    private WallType EnsureWallType(Document document, PanelToWallTypeSpec spec, out bool created)
    {
        created = false;
        if (spec.ExistingTypeId is not null)
        {
            if (document.GetElement(spec.ExistingTypeId) is WallType existing) return existing;
            throw new InvalidOperationException(PanelToWallText.ExistingTypeMismatchText(spec.TypeName));
        }

        // Safety net for a type created between planning and this transaction: never duplicate by
        // the same name.
        var existingByName = new FilteredElementCollector(document)
            .OfClass(typeof(WallType))
            .Cast<WallType>()
            .FirstOrDefault(type => string.Equals(type.Name?.Trim(), spec.TypeName, StringComparison.OrdinalIgnoreCase));
        if (existingByName is not null)
        {
            var existingStructure = existingByName.GetCompoundStructure();
            var matches = existingStructure is not null
                          && existingStructure.LayerCount == 1
                          && existingStructure.GetMaterialId(0) == spec.MaterialId
                          && Mm(Math.Abs(existingStructure.GetWidth() - spec.Thickness)) <= 0.5;
            if (!matches)
                throw new InvalidOperationException(PanelToWallText.ExistingTypeMismatchText(spec.TypeName));
            return existingByName;
        }

        var baseType = document.GetElement(spec.BaseTypeId) as WallType
                       ?? throw new InvalidOperationException(PanelToWallText.BaseTypeMissingText(
                           spec.BaseTypeName,
                           spec.BaseTypeFallbackNames));
        var createdType = baseType.Duplicate(spec.TypeName) as WallType
                          ?? throw new InvalidOperationException("Не удалось создать тип стены «" + spec.TypeName + "».");
        var structure = createdType.GetCompoundStructure()
                        ?? throw new InvalidOperationException(PanelToWallText.BaseTypeLayersText(spec.TypeName));
        if (structure.LayerCount != 1)
            throw new InvalidOperationException(PanelToWallText.BaseTypeLayersText(spec.TypeName));

        structure.SetLayerWidth(0, spec.Thickness);
        structure.SetMaterialId(0, spec.MaterialId);
        createdType.SetCompoundStructure(structure);

        SetTypeParameter(createdType, "Код по классификатору", spec.Code);
        SetTypeParameter(createdType, "Описание", spec.Description);
        created = true;
        return createdType;
    }

    private static void SetTypeParameter(WallType wallType, string name, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;

        var parameter = wallType.LookupParameter(name);
        if (parameter is null || parameter.IsReadOnly) return;

        try
        {
            parameter.Set(value);
        }
        catch (Exception)
        {
            // Описание типа не критично для геометрии.
        }
    }

    private static Line CreateWallLine(PanelToWallPlan plan, PanelToWallColumnPlan column)
    {
        // Wall.Create with flip=false puts the exterior side at the line's left normal, so the line
        // runs clockwise-rotated from the curtain wall's exterior normal. For that direction the
        // new wall gets the same exterior side as the curtain wall.
        var normal = plan.ExteriorNormal;
        var direction = new XYZ(normal.Y, -normal.X, 0);
        var half = column.Width / 2.0;
        var start = new XYZ(
            column.Center.X - direction.X * half,
            column.Center.Y - direction.Y * half,
            plan.LevelElevation);
        var end = new XYZ(
            column.Center.X + direction.X * half,
            column.Center.Y + direction.Y * half,
            plan.LevelElevation);
        return Line.CreateBound(start, end);
    }

    private static void SetIfcExportAs(Wall wall, string ifcExportAs)
    {
        if (string.IsNullOrWhiteSpace(ifcExportAs)) return;

        var parameter = wall.LookupParameter("IfcExportAs");
        if (parameter is null || parameter.IsReadOnly) return;

        try
        {
            parameter.Set(ifcExportAs);
        }
        catch (Exception)
        {
            // Класс IFC не критичен для геометрии.
        }
    }

    private static void CleanupStaleMullions(
        Document document,
        CurtainGrid grid,
        PanelToWallPlan plan,
        AppSettings settings)
    {
        var verticalThresholdMm = Math.Max(1, settings.VerticalMullionThresholdMm);
        var boundaryToleranceMm = Math.Max(0, settings.MullionBoundaryToleranceMm);
        var boundaries = new List<double> { plan.RowTopZ };
        for (var index = 1; index < plan.ULineZ.Count; index++) boundaries.Add(plan.ULineZ[index]);
        boundaries.Add(plan.HostTopZ);

        var toDelete = new List<ElementId>();
        foreach (var mullionId in grid.GetMullionIds())
        {
            var mullion = document.GetElement(mullionId);
            var box = mullion?.get_BoundingBox(null);
            if (box is null) continue;

            if (box.Max.Z < plan.RowTopZ - Feet(0.5))
            {
                toDelete.Add(mullionId);
                continue;
            }

            var vertical = Mm(box.Max.Z - box.Min.Z) > verticalThresholdMm;
            if (!vertical) continue;

            var startAligned = boundaries.Any(boundary => Mm(Math.Abs(box.Min.Z - boundary)) <= boundaryToleranceMm);
            var endAligned = boundaries.Any(boundary => Mm(Math.Abs(box.Max.Z - boundary)) <= boundaryToleranceMm);
            if (!startAligned || !endAligned) toDelete.Add(mullionId);
        }

        foreach (var mullionId in toDelete)
        {
            try
            {
                document.Delete(mullionId);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException(
                    "Не удалось удалить устаревший импост " + mullionId.ToLong() + ": " + exception.Message,
                    exception);
            }
        }
    }

    private static void ValidatePlanResult(
        Document document,
        PanelToWallPlan plan,
        IReadOnlyList<Wall> newWalls,
        IReadOnlyList<Wall> recreatedPanels,
        AppSettings settings)
    {
        var verticalThresholdMm = Math.Max(1, settings.VerticalMullionThresholdMm);
        var boundaryToleranceMm = Math.Max(0, settings.MullionBoundaryToleranceMm);
        var host = plan.Host;
        var hostBox = host.get_BoundingBox(null)
                      ?? throw new InvalidOperationException("У витража пропали габариты.");
        if (Mm(Math.Abs(hostBox.Min.Z - plan.RowTopZ)) > 1.0 || Mm(Math.Abs(hostBox.Max.Z - plan.HostTopZ)) > 1.0)
            throw new InvalidOperationException("Низ или верх витража после уменьшения не совпали с расчётом.");

        var grid = host.CurtainGrid ?? throw new InvalidOperationException(PanelToWallText.NoLevelOrGridText);
        var uLineIds = grid.GetUGridLineIds().ToList();
        if (uLineIds.Count != plan.ULineIds.Count - 1)
            throw new InvalidOperationException("После удаления нижней линии сетки осталось неверное число линий.");

        var remainingU = new List<double>();
        foreach (var gridLineId in uLineIds)
        {
            if (document.GetElement(gridLineId) is CurtainGridLine gridLine) remainingU.Add(CurtainGridZ(gridLine));
        }

        remainingU.Sort();
        for (var index = 0; index < remainingU.Count && index + 1 < plan.ULineZ.Count; index++)
        {
            if (Mm(Math.Abs(remainingU[index] - plan.ULineZ[index + 1])) > 1.0)
                throw new InvalidOperationException("Верхние линии сетки сместились после уменьшения витража.");
        }

        if (newWalls.Count != plan.Columns.Count || recreatedPanels.Count != plan.Columns.Count)
            throw new InvalidOperationException("Создано неверное число стен или панелей.");

        for (var index = 0; index < plan.Columns.Count; index++)
        {
            var column = plan.Columns[index];
            if (document.GetElement(column.PanelId.ToElementId()) is Panel panel
                && string.Equals(ReadTypeName(document, panel), plan.TargetPanelTypeName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Нижняя панель осталась в витраже.");

            var wall = newWalls[index];
            var wallBox = wall.get_BoundingBox(null)
                          ?? throw new InvalidOperationException("У новой стены нет габаритов.");
            if (Mm(Math.Abs(wallBox.Min.Z - plan.RowBaseZ)) > 1.0 || Mm(Math.Abs(wallBox.Max.Z - plan.RowTopZ)) > 1.0)
                throw new InvalidOperationException("Новая стена встала не по высоте панели.");
            if (wall.WorksetId != plan.HostWorksetId)
                throw new InvalidOperationException("Новая стена попала не в рабочий набор витража.");
            if (wall.Orientation.X * plan.ExteriorNormal.X + wall.Orientation.Y * plan.ExteriorNormal.Y < 0.99)
                throw new InvalidOperationException("Новая стена развёрнута не той стороной.");

            var glazing = recreatedPanels[index];
            var glazingBox = glazing.get_BoundingBox(null)
                             ?? throw new InvalidOperationException("У пересозданной стены-панели нет габаритов.");
            if (Mm(glazingBox.Min.Z - plan.RowTopZ) < -1.0)
                throw new InvalidOperationException("Пересозданная стена-панель заходит ниже нового низа витража.");
        }

        var boundaries = new List<double> { plan.RowTopZ };
        for (var index = 1; index < plan.ULineZ.Count; index++) boundaries.Add(plan.ULineZ[index]);
        boundaries.Add(plan.HostTopZ);
        foreach (var mullionId in grid.GetMullionIds())
        {
            var mullion = document.GetElement(mullionId);
            var box = mullion?.get_BoundingBox(null);
            if (box is null) continue;
            if (box.Max.Z < plan.RowTopZ - Feet(0.5))
                throw new InvalidOperationException("Под новым низом витража остался импост.");
            if (Mm(box.Max.Z - box.Min.Z) <= verticalThresholdMm) continue;

            var startAligned = boundaries.Any(boundary => Mm(Math.Abs(box.Min.Z - boundary)) <= boundaryToleranceMm);
            var endAligned = boundaries.Any(boundary => Mm(Math.Abs(box.Max.Z - boundary)) <= boundaryToleranceMm);
            if (!startAligned || !endAligned)
                throw new InvalidOperationException("После уменьшения остался устаревший импост.");
        }
    }

    private static double CurtainGridZ(CurtainGridLine line)
    {
        var curve = line.FullCurve;
        return (curve.GetEndPoint(0).Z + curve.GetEndPoint(1).Z) / 2.0;
    }
}
