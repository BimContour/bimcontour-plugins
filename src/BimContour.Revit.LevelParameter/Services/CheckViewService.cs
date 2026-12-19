using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.Services;

/// <summary>
///     Creates and opens the check views: one 3D view per included level, filtered to the elements
///     whose level parameter holds the level's value. Every view is created together with its
///     <see cref="ParameterFilterElement" /> and a view template carrying that filter, so the view is
///     template-driven and the level's filter can be reused for other views. The filter is a live
///     element — it matches by the parameter's current value, so a re-run of the fill shows up in the
///     view without touching it; changing the level's configured value instead requires recreating the
///     view, the filter stores the value at creation time. A check view left without a filter by an
///     earlier run (the parameter used to be unsupported) receives the filter on the next run — the
///     existing view stays, so its camera and section box survive.
/// </summary>
public sealed class CheckViewService
{
    private readonly ILogger<CheckViewService> _logger;

    public CheckViewService(ILogger<CheckViewService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     The names of every view in the document, compared case-insensitively.
    /// </summary>
    public HashSet<string> ListExistingViewNames(Document document)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in document.CollectElements().OfClass<View>().ToElements().Cast<View>())
            names.Add(view.Name);

        return names;
    }

    /// <summary>
    ///     Creates the rows' check views in one transaction. A view whose name already exists is
    ///     reported as already existing and not recreated — unless it is a check view left without a
    ///     filter, which receives the filter then. A row's failure does not abort the batch.
    /// </summary>
    public IReadOnlyList<CheckViewOutcome> CreateViews(
        Document document,
        string parameterName,
        IReadOnlyList<CheckViewPlanRow> rows,
        Action<ProgressReport>? progress = null)
    {
        var started = Stopwatch.StartNew();
        _logger.LogInformation("LevelParameter: создание проверочных видов начато — видов: {Count}.", rows.Count);

        var existingNames = ListExistingViewNames(document);
        var parameter = CheckViewFilterBuilder.Resolve(document, parameterName, out var resolveReason);
        var outcomes = new List<CheckViewOutcome>(rows.Count);

        using var transaction = new Transaction(document, "LevelParameter: Create check views");
        transaction.Start();

        if (rows.Count > 0)
            progress?.Invoke(new ProgressReport("Подготовка…", 0, rows.Count));

        var processed = 0;
        foreach (var row in rows)
        {
            processed++;

            if (existingNames.Contains(row.ViewName))
            {
                outcomes.Add(CreateExistingOutcome(document, parameterName, parameter, resolveReason, row));
                ReportProgress(progress, processed, rows.Count);
                continue;
            }

            var outcome = CreateView(document, parameterName, parameter, resolveReason, row);
            outcomes.Add(outcome);

            // Duplicate level names produce duplicate view names; the first created view wins the
            // name, a failed row creates nothing and must not block its namesake.
            if (outcome.Status is CheckViewOutcomeStatus.Created or CheckViewOutcomeStatus.CreatedWithoutFilter)
                existingNames.Add(row.ViewName);

            ReportProgress(progress, processed, rows.Count);
        }

        // The creation loop is over: the commit is the last phase and Revit can surface a warning
        // dialog here — the bar must not sit at 100% pretending the run is done.
        progress?.Invoke(new ProgressReport("Фиксация изменений…", rows.Count, rows.Count));
        transaction.Commit();

        _logger.LogInformation(
            "LevelParameter: создание проверочных видов завершено за {Elapsed} мс — создано: {Created}, без фильтра: {WithoutFilter}, уже существуют: {AlreadyExists}, ошибок: {Failed}.",
            started.ElapsedMilliseconds,
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Created),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.CreatedWithoutFilter),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.AlreadyExists),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Failed));

        return outcomes;
    }

    /// <summary>
    ///     Activates the rows' views one by one; the last activated view stays current. Rows whose
    ///     view does not exist are reported as missing.
    /// </summary>
    public IReadOnlyList<CheckViewOutcome> OpenViews(
        UIDocument uiDocument,
        IReadOnlyList<IViewPlanRow> rows,
        Action<ProgressReport>? progress = null)
    {
        var started = Stopwatch.StartNew();
        _logger.LogInformation("LevelParameter: открытие проверочных видов начато — видов: {Count}.", rows.Count);

        var viewsByName = new Dictionary<string, View>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in uiDocument.Document.CollectElements().OfClass<View>().ToElements().Cast<View>())
        {
            if (!viewsByName.ContainsKey(view.Name))
                viewsByName[view.Name] = view;
        }

        if (rows.Count > 0)
            progress?.Invoke(new ProgressReport("Подготовка…", 0, rows.Count));

        var outcomes = new List<CheckViewOutcome>(rows.Count);
        var processed = 0;
        foreach (var row in rows)
        {
            processed++;

            if (!viewsByName.TryGetValue(row.ViewName, out var view))
            {
                outcomes.Add(new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Missing, string.Empty));
                ReportProgress(progress, processed, rows.Count);
                continue;
            }

            outcomes.Add(OpenView(uiDocument, row.Key, view));
            ReportProgress(progress, processed, rows.Count);
        }

        _logger.LogInformation(
            "LevelParameter: открытие проверочных видов завершено за {Elapsed} мс — открыто: {Opened}, отсутствуют: {Missing}, ошибок: {Failed}.",
            started.ElapsedMilliseconds,
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Opened),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Missing),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Failed));

        return outcomes;
    }

    /// <summary>
    ///     Reports the iteration counter: a view that already exists or is missing advances the bar too.
    /// </summary>
    private static void ReportProgress(Action<ProgressReport>? progress, int processed, int total) =>
        progress?.Invoke(new ProgressReport($"Виды: {processed}/{total}", processed, total));

    private CheckViewOutcome OpenView(UIDocument uiDocument, string key, View view)
    {
        try
        {
            uiDocument.RequestViewChange(view);
            return new CheckViewOutcome(key, CheckViewOutcomeStatus.Opened, string.Empty);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "LevelParameter: не удалось открыть вид «{ViewName}».", view.Name);
            return new CheckViewOutcome(key, CheckViewOutcomeStatus.Failed, exception.Message);
        }
    }

    private CheckViewOutcome CreateView(
        Document document,
        string parameterName,
        CheckViewFilterBuilder.ResolvedFilterParameter? parameter,
        string resolveReason,
        CheckViewPlanRow row)
    {
        var familyTypeId = ThreeDimensionalFamilyTypeId(document);
        if (familyTypeId == ElementId.InvalidElementId)
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Failed, "В документе нет типа вида «3D».");

        // One row's failure rolls back only its own view, not the whole batch.
        using var subTransaction = new SubTransaction(document);
        subTransaction.Start();
        try
        {
            var view = View3D.CreateIsometric(document, familyTypeId);
            view.Name = row.ViewName;

            // The check view shows only the host model: linked files and scope boxes are hidden.
            // The project's default 3D view template (applied to the fresh view by Revit) may show
            // them, so its overrides are dropped first — the hides below then become the view's
            // own settings, carried into the plugin's template at the end.
            view.ViewTemplateId = ElementId.InvalidElementId;
            view.SetCategoryHidden(BuiltInCategory.OST_RvtLinks.ToElementId(), true);
            view.SetCategoryHidden(BuiltInCategory.OST_VolumeOfInterest.ToElementId(), true);

            // Marked after the default template is detached, so its controlled parameters cannot
            // block the write; the plugin's own template is marked explicitly below.
            CheckGroupMarker.Mark(document, view);

            // The template references the filter, so the stale template goes first: the filter can
            // then be deleted without remaining references. Both are recreated below.
            RemoveStaleTemplate(document, row.TemplateName);
            RemoveStaleFilter(document, row.ViewName);

            var reason = resolveReason;
            ParameterFilterElement? filter = null;
            if (parameter is not null)
                filter = CheckViewFilterBuilder.Build(document, parameterName, parameter, row, out reason);
            if (filter is null)
            {
                _logger.LogWarning(
                    "LevelParameter: проверочный вид «{ViewName}» создан без фильтра — фильтр не построен: {Reason}",
                    row.ViewName,
                    reason);
                subTransaction.Commit();
                return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.CreatedWithoutFilter, reason);
            }

            view.AddFilter(filter.Id);
            // The filter hides every element the rule matches; the rule is inverted (parameter
            // differs from the level's value), so the view shows only this level's elements.
            view.SetFilterVisibility(filter.Id, false);

            // The template inherits the filter and its visibility from the view; assigning it back
            // makes the view template-driven, so the level's filter can be reused for other views.
            var template = view.CreateViewTemplate();
            template.Name = row.TemplateName;
            CheckGroupMarker.Mark(document, template);
            view.ViewTemplateId = template.Id;

            subTransaction.Commit();
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Created, string.Empty);
        }
        catch (Exception exception)
        {
            subTransaction.RollBack();
            _logger.LogError(exception, "LevelParameter: не удалось создать проверочный вид «{ViewName}».", row.ViewName);
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Failed, exception.Message);
        }
    }

    /// <summary>
    ///     The row's outcome when a view with its name already exists: the check view left without a
    ///     filter by an earlier run receives the filter and its template; a filtered view and a view
    ///     outside the plugin's shape are reported as already existing and left untouched.
    /// </summary>
    private CheckViewOutcome CreateExistingOutcome(
        Document document,
        string parameterName,
        CheckViewFilterBuilder.ResolvedFilterParameter? parameter,
        string resolveReason,
        CheckViewPlanRow row)
    {
        var unfiltered = FindUnfilteredCheckView(document, row.ViewName);
        if (unfiltered is null)
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.AlreadyExists, string.Empty);

        _logger.LogInformation(
            "LevelParameter: проверочный вид «{ViewName}» существует без фильтра — добавляю фильтр.",
            row.ViewName);

        return UpgradeView(document, parameterName, parameter, resolveReason, row, unfiltered);
    }

    /// <summary>
    ///     Adds the isolation filter and the template to an existing check view. The view keeps its
    ///     camera, section box and placement: nothing is deleted, so a failed build simply leaves the
    ///     view as it was.
    /// </summary>
    private CheckViewOutcome UpgradeView(
        Document document,
        string parameterName,
        CheckViewFilterBuilder.ResolvedFilterParameter? parameter,
        string resolveReason,
        CheckViewPlanRow row,
        View view)
    {
        // One row's failure rolls back only its own filter, not the whole batch.
        using var subTransaction = new SubTransaction(document);
        subTransaction.Start();
        try
        {
            // The stale template and filter go before the fresh filter is built: the fresh one takes
            // the same name, so a delayed cleanup would delete it.
            RemoveStaleTemplate(document, row.TemplateName);
            RemoveStaleFilter(document, row.ViewName);

            var reason = resolveReason;
            ParameterFilterElement? filter = null;
            if (parameter is not null)
                filter = CheckViewFilterBuilder.Build(document, parameterName, parameter, row, out reason);
            if (filter is null)
            {
                subTransaction.RollBack();
                _logger.LogWarning(
                    "LevelParameter: проверочный вид «{ViewName}» остаётся без фильтра — фильтр не построен: {Reason}",
                    row.ViewName,
                    reason);
                return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.AlreadyExists, reason);
            }

            view.AddFilter(filter.Id);
            view.SetFilterVisibility(filter.Id, false);

            var template = view.CreateViewTemplate();
            template.Name = row.TemplateName;
            CheckGroupMarker.Mark(document, template);
            view.ViewTemplateId = template.Id;

            subTransaction.Commit();
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Created, string.Empty);
        }
        catch (Exception exception)
        {
            subTransaction.RollBack();
            _logger.LogError(exception, "LevelParameter: не удалось добавить фильтр к проверочному виду «{ViewName}».", row.ViewName);
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Failed, exception.Message);
        }
    }

    /// <summary>
    ///     The existing check view with the planned name when it carries neither a view filter nor a
    ///     view template — the shape a check view left without a filter has; any other view is not the
    ///     plugin's to modify and returns <see langword="null" />.
    /// </summary>
    private static View? FindUnfilteredCheckView(Document document, string viewName)
    {
        return document.CollectElements()
            .OfClass<View3D>()
            .ToElements()
            .Cast<View3D>()
            .FirstOrDefault(view => !view.IsTemplate
                && string.Equals(view.Name, viewName, StringComparison.OrdinalIgnoreCase)
                && view.ViewTemplateId == ElementId.InvalidElementId
                && view.GetFilters().Count == 0);
    }

    /// <summary>
    ///     Deletes the same-named view template left behind by a deleted check view, so the new
    ///     template can be rebuilt from the level's current value. The template carries the plugin's
    ///     name convention and is managed by the plugin; views that still use it lose the assignment.
    /// </summary>
    private void RemoveStaleTemplate(Document document, string templateName)
    {
        var stale = document.CollectElements()
            .OfClass<View>()
            .ToElements()
            .Cast<View>()
            .FirstOrDefault(view => view.IsTemplate && string.Equals(view.Name, templateName, StringComparison.OrdinalIgnoreCase));
        if (stale is null) return;

        _logger.LogWarning("LevelParameter: удаляю шаблон вида «{TemplateName}» перед пересозданием проверочного вида.", templateName);
        document.Delete(stale.Id);
    }

    /// <summary>
    ///     Deletes the same-named filter left behind by a deleted check view, so the new view's
    ///     filter can be rebuilt from the level's current value. The filter carries the plugin's
    ///     view-name convention and is managed by the plugin.
    /// </summary>
    internal void RemoveStaleFilter(Document document, string viewName)
    {
        var stale = document.CollectElements()
            .OfClass<ParameterFilterElement>()
            .ToElements()
            .FirstOrDefault(filter => string.Equals(filter.Name, viewName, StringComparison.OrdinalIgnoreCase));
        if (stale is null) return;

        _logger.LogWarning("LevelParameter: удаляю фильтр «{FilterName}» перед пересозданием вида.", viewName);
        document.Delete(stale.Id);
    }

    /// <summary>
    ///     The document's 3D view family type, or the invalid id when the document has none.
    /// </summary>
    private static ElementId ThreeDimensionalFamilyTypeId(Document document)
    {
        var familyType = document.CollectElements()
            .OfClass<ViewFamilyType>()
            .ToElements()
            .Cast<ViewFamilyType>()
            .FirstOrDefault(candidate => candidate.ViewFamily == ViewFamily.ThreeDimensional);

        return familyType?.Id ?? ElementId.InvalidElementId;
    }
}
