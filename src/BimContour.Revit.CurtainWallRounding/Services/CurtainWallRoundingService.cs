using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.CurtainWallRounding.Core.Planning;
using BimContour.Revit.CurtainWallRounding.Core.Rounding;
using BimContour.Revit.CurtainWallRounding.Localization;
using BimContour.Revit.CurtainWallRounding.Models;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.CurtainWallRounding.Services;

/// <summary>
///     The Revit half of the module: reads the curtain wall location lines into table rows and
///     changes their lengths in one undoable operation. Must run on the Revit thread.
/// </summary>
/// <remarks>
///     <para>
///         The length of a curtain wall is the length of its <see cref="LocationCurve" /> — the same
///         value the «Длина» schedule field shows. The rounding moves the curve endpoint(s) and lets
///         Revit rebuild the curtain grid, panels and mullions, so the whole wall stays one valid
///         element and keeps its type, height and parameters.
///     </para>
///     <para>
///         Some curtain walls have geometric constraints that keep one endpoint fixed: Revit accepts
///         the new curve on commit but restores the constrained point, so the changed length does not
///         stick. The automatic anchor therefore first tries the start point fixed and then retries
///         the unchanged walls with the end point fixed. Any wall whose length still did not reach
///         the target is reverted to the original curve and reported as an error — the run never
///         leaves a half-applied length behind.
///     </para>
/// </remarks>
public sealed class CurtainWallRoundingService
{
    private const double VerificationToleranceMillimeters = 0.01d;

    private readonly ILogger<CurtainWallRoundingService> _logger;

    /// <summary>Creates the service.</summary>
    /// <param name="logger">Diagnostics sink.</param>
    public CurtainWallRoundingService(ILogger<CurtainWallRoundingService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Reads the curtain walls in scope and builds the rounding plan without changing the model.
    /// </summary>
    /// <param name="document">The active document.</param>
    /// <param name="direction">Whether the nearest, upper or lower multiple is the target.</param>
    /// <param name="scope">All curtain walls of the document or only the selected ones.</param>
    /// <param name="selectedIds">The current model selection; used only by the selection scope.</param>
    /// <returns>The plan rows and selection counters.</returns>
    public RoundingScanResult Scan(
        Document document,
        RoundingDirection direction,
        RoundingScope scope,
        ICollection<ElementId>? selectedIds)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var walls = new List<Wall>();
        var selectedCount = 0;
        var ignoredCount = 0;
        if (scope == RoundingScope.SelectedOnly)
        {
            if (selectedIds is not null)
            {
                selectedCount = selectedIds.Count;
                var seen = new HashSet<long>();
                foreach (var elementId in selectedIds)
                {
                    if (elementId is null) continue;

                    Element? element = null;
                    try
                    {
                        element = document.GetElement(elementId);
                    }
                    catch (Exception exception)
                    {
                        _logger.LogDebug(exception, "CurtainWallRounding: не удалось прочитать выбранный элемент {Id}.", elementId);
                    }

                    if (element is Wall wall && IsCurtainWall(wall))
                    {
                        if (seen.Add(ElementIdCompat.ToLong(wall.Id))) walls.Add(wall);
                    }
                    else
                    {
                        ignoredCount++;
                    }
                }
            }
        }
        else
        {
            foreach (Wall wall in document.CollectElements().OfClass<Wall>().ToElements())
            {
                if (IsCurtainWall(wall)) walls.Add(wall);
            }
        }

        walls.Sort((left, right) => ElementIdCompat.ToLong(left.Id).CompareTo(ElementIdCompat.ToLong(right.Id)));

        var samples = new List<CurtainWallLengthSample>(walls.Count);
        foreach (var wall in walls)
        {
            var typeName = string.Empty;
            var levelName = string.Empty;
            Curve? curve = null;
            try
            {
                typeName = document.GetElement(wall.GetTypeId())?.Name ?? string.Empty;
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "CurtainWallRounding: не удалось прочитать тип витража {Id}.", wall.Id);
            }

            try
            {
                var levelId = wall.LevelId;
                if (levelId is not null && levelId != ElementId.InvalidElementId)
                    levelName = (document.GetElement(levelId) as Level)?.Name ?? string.Empty;
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "CurtainWallRounding: не удалось прочитать уровень витража {Id}.", wall.Id);
            }

            try
            {
                curve = (wall.Location as LocationCurve)?.Curve;
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "CurtainWallRounding: не удалось прочитать линию витража {Id}.", wall.Id);
            }

            var lengthMillimeters = curve?.Length.ToMillimeters() ?? 0d;
            samples.Add(new CurtainWallLengthSample(
                ElementIdCompat.ToLong(wall.Id),
                typeName,
                levelName,
                lengthMillimeters,
                curve is Line));
        }

        var plan = RoundingPlanner.Plan(samples, direction);
        var rows = new List<RoundingRow>(plan.Rows.Count);
        foreach (var planRow in plan.Rows) rows.Add(CreateRow(planRow));
        return new RoundingScanResult(rows, selectedCount, ignoredCount);
    }

    /// <summary>
    ///     Changes the length of every planned wall to its target in one undoable operation. The rows
    ///     are updated in place with the actual outcome; a document-level problem is returned as the
    ///     result's <see cref="RoundingRunResult.Issue" />.
    /// </summary>
    /// <param name="document">The document the rows were captured from.</param>
    /// <param name="rows">The plan rows; only rows in <see cref="RoundingRowStatus.Planned" /> are attempted.</param>
    /// <param name="anchorMode">Which part of the location line stays in place.</param>
    /// <param name="progress">Optional progress sink for the shared progress window.</param>
    /// <returns>The run-level outcome; the per-wall outcomes are in the rows.</returns>
    public RoundingRunResult Apply(
        Document document,
        IReadOnlyList<RoundingRow> rows,
        AnchorMode anchorMode,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (rows is null) throw new ArgumentNullException(nameof(rows));
        if (anchorMode is not (AnchorMode.Auto or AnchorMode.Start or AnchorMode.End or AnchorMode.Center))
            throw new ArgumentOutOfRangeException(nameof(anchorMode), anchorMode, "Неизвестный режим привязки.");

        if (document.IsReadOnly) return new RoundingRunResult(RoundingRunIssue.ReadOnlyDocument);

        var eligible = new List<ApplyItem>();
        foreach (var row in rows)
        {
            if (row.Status != RoundingRowStatus.Planned) continue;
            row.Detail = string.Empty;

            if (!ElementIdCompat.TryCreate(row.ElementId, out var elementId) || elementId is null)
            {
                row.Status = RoundingRowStatus.NotFound;
                row.Detail = CurtainWallRoundingText.WallNotFoundText;
                continue;
            }

            Wall? wall = null;
            try
            {
                wall = document.GetElement(elementId) as Wall;
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "CurtainWallRounding: не удалось прочитать витраж {Id}.", row.ElementId);
            }

            if (wall is null || !IsCurtainWall(wall))
            {
                row.Status = RoundingRowStatus.NotFound;
                row.Detail = CurtainWallRoundingText.WallNotFoundText;
                continue;
            }

            Line? line = null;
            try
            {
                line = (wall.Location as LocationCurve)?.Curve as Line;
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "CurtainWallRounding: не удалось прочитать линию витража {Id}.", row.ElementId);
            }

            if (line is null)
            {
                row.Status = RoundingRowStatus.Error;
                row.Detail = CurtainWallRoundingText.CurveNotLineText;
                continue;
            }

            var currentLength = line.Length.ToMillimeters();
            if (Math.Abs(currentLength - row.OriginalLengthMillimeters) > VerificationToleranceMillimeters)
            {
                row.Status = RoundingRowStatus.Error;
                row.Detail = string.Format(
                    CultureInfo.CurrentCulture,
                    CurtainWallRoundingText.StaleLengthFormatText,
                    currentLength.ToString("0.##", CultureInfo.CurrentCulture));
                continue;
            }

            if (Math.Abs(currentLength - row.TargetLengthMillimeters) <= LengthRounding.ToleranceMillimeters)
            {
                row.Status = RoundingRowStatus.AlreadyMultiple;
                continue;
            }

            eligible.Add(new ApplyItem(row, wall, line.GetEndPoint(0), line.GetEndPoint(1)));
        }

        if (eligible.Count == 0) return new RoundingRunResult(RoundingRunIssue.None);

        var checkoutError = TryCheckoutWorksets(document, eligible.Select(item => item.Wall));
        var editable = new List<ApplyItem>();
        foreach (var item in eligible)
        {
            if (!IsWorksetEditable(document, item.Wall))
            {
                item.Row.Status = RoundingRowStatus.WorksetNotEditable;
                item.Row.Detail = checkoutError ?? string.Empty;
                continue;
            }

            editable.Add(item);
        }

        if (editable.Count == 0) return new RoundingRunResult(RoundingRunIssue.None);

        using var group = new TransactionGroup(document, CurtainWallRoundingConstants.TransactionName);
        try
        {
            if (group.Start() != TransactionStatus.Started)
                return new RoundingRunResult(RoundingRunIssue.TransactionFailed);

            progress?.Invoke(new ProgressReport(CurtainWallRoundingText.ProgressRoundingText, 0, editable.Count));
            var firstAnchor = anchorMode == AnchorMode.Auto ? AnchorMode.Start : anchorMode;
            var firstPass = RunRoundingPass(document, editable, firstAnchor, progress);
            if (!firstPass.Committed)
            {
                Rollback(group);
                MarkFailed(editable, firstPass.Detail ?? CurtainWallRoundingText.TransactionFailedText);
                return new RoundingRunResult(RoundingRunIssue.TransactionFailed, firstPass.Detail);
            }

            progress?.Invoke(new ProgressReport(CurtainWallRoundingText.ProgressVerifyingText, editable.Count, editable.Count));
            var retry = new List<ApplyItem>();
            var failed = new List<ApplyItem>();
            foreach (var item in editable)
            {
                if (item.Row.Status != RoundingRowStatus.Planned) continue;

                var actual = ReadLength(item.Wall);
                if (Reached(actual, item.Row.TargetLengthMillimeters))
                {
                    item.Row.Status = RoundingRowStatus.Rounded;
                    item.Row.Detail = string.Empty;
                    continue;
                }

                if (anchorMode == AnchorMode.Auto && HasOriginalLine(item))
                    retry.Add(item);
                else
                    failed.Add(item);
            }

            if (retry.Count > 0)
            {
                var secondPass = RunRoundingPass(document, retry, AnchorMode.End, progress);
                if (!secondPass.Committed)
                {
                    Rollback(group);
                    MarkFailed(editable, secondPass.Detail ?? CurtainWallRoundingText.TransactionFailedText);
                    return new RoundingRunResult(RoundingRunIssue.TransactionFailed, secondPass.Detail);
                }

                foreach (var item in retry)
                {
                    if (item.Row.Status != RoundingRowStatus.Planned) continue;

                    var actual = ReadLength(item.Wall);
                    if (Reached(actual, item.Row.TargetLengthMillimeters))
                    {
                        item.Row.Status = RoundingRowStatus.Rounded;
                        item.Row.Detail = string.Empty;
                    }
                    else
                    {
                        failed.Add(item);
                    }
                }
            }

            var needsRevert = new List<ApplyItem>();
            foreach (var item in failed)
            {
                if (item.Row.Status != RoundingRowStatus.Planned) continue;
                if (!HasOriginalLine(item)) needsRevert.Add(item);
            }

            if (needsRevert.Count > 0)
            {
                progress?.Invoke(new ProgressReport(CurtainWallRoundingText.ProgressVerifyingText, editable.Count, editable.Count));
                var revertPass = RunRevertPass(document, needsRevert, progress);
                if (!revertPass.Committed)
                {
                    Rollback(group);
                    MarkFailed(editable, revertPass.Detail ?? CurtainWallRoundingText.TransactionFailedText);
                    return new RoundingRunResult(RoundingRunIssue.TransactionFailed, revertPass.Detail);
                }
            }

            foreach (var item in failed)
            {
                if (item.Row.Status != RoundingRowStatus.Planned) continue;

                var actual = ReadLength(item.Wall);
                item.Row.Status = RoundingRowStatus.Error;
                item.Row.Detail = string.Format(
                    CultureInfo.CurrentCulture,
                    CurtainWallRoundingText.RoundingNotAppliedFormatText,
                    actual.ToString("0.##", CultureInfo.CurrentCulture),
                    item.Row.TargetLengthMillimeters.ToString("0.##", CultureInfo.CurrentCulture));
            }

            // Later passes can move joined walls again. Verify the final geometry before exposing a single undo step.
            foreach (var item in editable)
            {
                var verified = item.Row.Status == RoundingRowStatus.Rounded
                    ? Reached(ReadLength(item.Wall), item.Row.TargetLengthMillimeters)
                    : HasOriginalLine(item);
                if (verified) continue;

                _logger.LogWarning("CurtainWallRounding: итоговая проверка геометрии витража {Id} не прошла.", item.Row.ElementId);
                Rollback(group);
                MarkFailed(editable, CurtainWallRoundingText.TransactionFailedText);
                return new RoundingRunResult(RoundingRunIssue.TransactionFailed);
            }

            if (group.Assimilate() != TransactionStatus.Committed)
            {
                Rollback(group);
                MarkFailed(editable, CurtainWallRoundingText.TransactionFailedText);
                return new RoundingRunResult(RoundingRunIssue.TransactionFailed);
            }

            _logger.LogInformation(
                "CurtainWallRounding: округлено {Rounded} из {Attempted} витражей; ошибок {Errors}, не выкуплено {Worksets}.",
                rows.Count(row => row.Status == RoundingRowStatus.Rounded),
                rows.Count(row => row.Status == RoundingRowStatus.Rounded
                    || row.Status == RoundingRowStatus.Error
                    || row.Status == RoundingRowStatus.WorksetNotEditable
                    || row.Status == RoundingRowStatus.NotFound),
                rows.Count(row => row.Status == RoundingRowStatus.Error),
                rows.Count(row => row.Status == RoundingRowStatus.WorksetNotEditable));
            return new RoundingRunResult(RoundingRunIssue.None);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "CurtainWallRounding: транзакция округления витражей не выполнена.");
            Rollback(group);
            MarkFailed(editable, exception.Message);
            return new RoundingRunResult(RoundingRunIssue.TransactionFailed, exception.Message);
        }
    }

    private static RoundingRow CreateRow(RoundingPlanRow planRow)
    {
        var status = planRow.Action switch
        {
            RoundingAction.Round => RoundingRowStatus.Planned,
            RoundingAction.Unchanged => RoundingRowStatus.AlreadyMultiple,
            _ => RoundingRowStatus.Unsupported
        };
        var detail = planRow.Action == RoundingAction.Skip
            ? CurtainWallRoundingText.SkipReasonLabel(planRow.SkipReason)
            : string.Empty;
        return new RoundingRow(
            planRow.ElementId,
            planRow.TypeName,
            planRow.LevelName,
            planRow.OriginalLengthMillimeters,
            planRow.TargetLengthMillimeters)
        {
            Status = status,
            Detail = detail
        };
    }

    private static bool IsCurtainWall(Wall wall)
    {
        try
        {
            return wall.WallType.Kind == WallKind.Curtain;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private PassOutcome RunRoundingPass(
        Document document,
        IReadOnlyList<ApplyItem> items,
        AnchorMode anchor,
        Action<ProgressReport>? progress)
    {
        using var transaction = new Transaction(document, CurtainWallRoundingConstants.TransactionName);
        try
        {
            var preprocessor = StartPass(transaction);
            for (var index = 0; index < items.Count; index++)
            {
                var item = items[index];
                if (item.Row.Status != RoundingRowStatus.Planned) continue;

                progress?.Invoke(new ProgressReport(CurtainWallRoundingText.ProgressRoundingText, index, items.Count));
                try
                {
                    var location = item.Wall.Location as LocationCurve;
                    if (location is null)
                    {
                        item.Row.Status = RoundingRowStatus.Error;
                        item.Row.Detail = CurtainWallRoundingText.CurveNotLineText;
                        continue;
                    }

                    location.Curve = BuildTargetLine(item.Start, item.End, item.Row.TargetLengthMillimeters, anchor);
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(
                        exception,
                        "CurtainWallRounding: не удалось изменить длину витража {ElementId}: {Error}.",
                        item.Row.ElementId,
                        exception.Message);
                    item.Row.Status = RoundingRowStatus.Error;
                    item.Row.Detail = exception.Message;
                }
            }

            progress?.Invoke(new ProgressReport(CurtainWallRoundingText.ProgressCommittingText, items.Count, items.Count));
            var status = transaction.Commit();
            if (status != TransactionStatus.Committed)
            {
                _logger.LogWarning("CurtainWallRounding: Revit отменил транзакцию округления витражей.");
                return new PassOutcome(false, preprocessor.Error);
            }

            _logger.LogInformation(
                "CurtainWallRounding: проход {Anchor} зафиксирован, предупреждений о наложении {Warnings}.",
                anchor,
                preprocessor.OverlapWarnings);
            return new PassOutcome(true, null);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "CurtainWallRounding: проход округления витражей не выполнен.");
            try
            {
                if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
            }
            catch (Exception rollbackException)
            {
                _logger.LogWarning(rollbackException, "CurtainWallRounding: не удалось откатить транзакцию прохода.");
            }

            return new PassOutcome(false, exception.Message);
        }
    }

    private PassOutcome RunRevertPass(
        Document document,
        IReadOnlyList<ApplyItem> items,
        Action<ProgressReport>? progress)
    {
        using var transaction = new Transaction(document, CurtainWallRoundingConstants.TransactionName);
        try
        {
            var preprocessor = StartPass(transaction);
            for (var index = 0; index < items.Count; index++)
            {
                var item = items[index];
                progress?.Invoke(new ProgressReport(CurtainWallRoundingText.ProgressRoundingText, index, items.Count));
                try
                {
                    if (item.Wall.Location is LocationCurve location)
                        location.Curve = Line.CreateBound(item.Start, item.End);
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(
                        exception,
                        "CurtainWallRounding: не удалось вернуть исходную длину витража {ElementId}: {Error}.",
                        item.Row.ElementId,
                        exception.Message);
                }
            }

            progress?.Invoke(new ProgressReport(CurtainWallRoundingText.ProgressCommittingText, items.Count, items.Count));
            var status = transaction.Commit();
            return status == TransactionStatus.Committed
                ? new PassOutcome(true, null)
                : new PassOutcome(false, preprocessor.Error);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "CurtainWallRounding: не удалось откатить неудачные изменения длин.");
            try
            {
                if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
            }
            catch (Exception rollbackException)
            {
                _logger.LogWarning(rollbackException, "CurtainWallRounding: не удалось откатить транзакцию возврата.");
            }

            return new PassOutcome(false, exception.Message);
        }
    }

    private static CurtainWallFailurePreprocessor StartPass(Transaction transaction)
    {
        if (transaction.Start() != TransactionStatus.Started)
            throw new InvalidOperationException(CurtainWallRoundingText.TransactionFailedText);

        var preprocessor = new CurtainWallFailurePreprocessor();
        var options = transaction.GetFailureHandlingOptions();
        options.SetFailuresPreprocessor(preprocessor);
        options.SetClearAfterRollback(true);
        options.SetForcedModalHandling(true);
        transaction.SetFailureHandlingOptions(options);
        return preprocessor;
    }

    private static Line BuildTargetLine(XYZ start, XYZ end, double targetLengthMillimeters, AnchorMode anchor)
    {
        var direction = (end - start).Normalize();
        var targetFeet = targetLengthMillimeters.FromMillimeters();
        switch (anchor)
        {
            case AnchorMode.Start:
                return Line.CreateBound(start, start + direction * targetFeet);
            case AnchorMode.End:
                return Line.CreateBound(end - direction * targetFeet, end);
            case AnchorMode.Center:
                {
                    var midpoint = start + direction * (start.DistanceTo(end) / 2d);
                    return Line.CreateBound(midpoint - direction * (targetFeet / 2d), midpoint + direction * (targetFeet / 2d));
                }
            default:
                throw new ArgumentOutOfRangeException(nameof(anchor), anchor, "Для автоматической привязки нужен конкретный конец.");
        }
    }

    private static double ReadLength(Wall wall) =>
        ((LocationCurve)wall.Location).Curve.Length.ToMillimeters();

    private static bool Reached(double actual, double target) =>
        Math.Abs(actual - target) <= VerificationToleranceMillimeters;

    private static bool HasOriginalLine(ApplyItem item)
    {
        return item.Wall.Location is LocationCurve { Curve: Line line }
            && line.GetEndPoint(0).DistanceTo(item.Start).ToMillimeters() <= VerificationToleranceMillimeters
            && line.GetEndPoint(1).DistanceTo(item.End).ToMillimeters() <= VerificationToleranceMillimeters;
    }

    private static void MarkFailed(IEnumerable<ApplyItem> items, string detail)
    {
        foreach (var item in items)
        {
            item.Row.Status = RoundingRowStatus.Error;
            item.Row.Detail = detail;
        }
    }

    private void Rollback(TransactionGroup group)
    {
        try
        {
            if (group.GetStatus() == TransactionStatus.Started) group.RollBack();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "CurtainWallRounding: не удалось откатить группу транзакций округления.");
        }
    }

    /// <summary>
    ///     Checks out the worksets of the given curtain walls that are not owned by the current user.
    ///     Returns the checkout failure message, or <see langword="null" /> when nothing had to be
    ///     checked out or the checkout succeeded.
    /// </summary>
    private string? TryCheckoutWorksets(Document document, IEnumerable<Wall> walls)
    {
        if (!document.IsWorkshared || document.IsDetached) return null;

        var worksetTable = document.GetWorksetTable();
        var worksetsToCheckout = new HashSet<WorksetId>();
        foreach (var wall in walls)
        {
            var worksetId = ReadWorksetId(wall);
            if (worksetId == WorksetId.InvalidWorksetId) continue;

            try
            {
                var workset = worksetTable.GetWorkset(worksetId);
                if (workset is null || workset.IsEditable) continue;
            }
            catch (Exception)
            {
                // An unreadable workset is reported by the per-row editability check below.
                continue;
            }

            worksetsToCheckout.Add(worksetId);
        }

        if (worksetsToCheckout.Count == 0) return null;

        try
        {
            var checkedOut = WorksharingUtils.CheckoutWorksets(document, worksetsToCheckout.ToList());
            _logger.LogInformation(
                "CurtainWallRounding: выкуплено рабочих наборов: {CheckedOut} из {Requested}.",
                checkedOut.Count,
                worksetsToCheckout.Count);
            return null;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "CurtainWallRounding: не удалось выкупить рабочие наборы перед округлением.");
            return exception.Message;
        }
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

    private sealed class ApplyItem
    {
        public ApplyItem(RoundingRow row, Wall wall, XYZ start, XYZ end)
        {
            Row = row;
            Wall = wall;
            Start = start;
            End = end;
        }

        public RoundingRow Row { get; }

        public Wall Wall { get; }

        public XYZ Start { get; }

        public XYZ End { get; }
    }

    private sealed class PassOutcome
    {
        public PassOutcome(bool committed, string? detail)
        {
            Committed = committed;
            Detail = detail;
        }

        public bool Committed { get; }

        public string? Detail { get; }
    }
}
