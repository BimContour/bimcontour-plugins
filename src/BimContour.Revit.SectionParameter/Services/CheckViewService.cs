using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SectionParameter.Services;

/// <summary>
///     Creates and opens the check views: one 3D view per included form, filtered to the elements
///     whose section parameter holds the form's name. Every view is created together with its
///     <see cref="ParameterFilterElement" /> and a view template carrying that filter, so the view is
///     template-driven and the form's filter can be reused for other views. The filter is a live
///     element — it matches by the parameter's current value, so a re-run of the fill shows up in the
///     view without touching it; renaming a form requires recreating the view, the filter stores the
///     value at creation time.
/// </summary>
public sealed class CheckViewService
{
    private readonly ILogger<CheckViewService> _logger;

    public CheckViewService(ILogger<CheckViewService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     The names of the existing check views: every non-template 3D view, compared
    ///     case-insensitively. A same-named schedule, sheet or view template does not count — the
    ///     plugin only creates and opens its own 3D views.
    /// </summary>
    public HashSet<string> ListExistingViewNames(Document document)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in document.CollectElements().OfClass<View>().ToElements().Cast<View>())
        {
            if (view is View3D { IsTemplate: false })
                names.Add(view.Name);
        }

        return names;
    }

    /// <summary>
    ///     Creates the rows' check views in one transaction. A view whose name already exists is
    ///     reported as already existing and not recreated; a row's failure does not abort the batch.
    /// </summary>
    public IReadOnlyList<CheckViewOutcome> CreateViews(
        Document document,
        string parameterName,
        IReadOnlyList<CheckViewPlanRow> rows,
        Action<ProgressReport>? progress = null)
    {
        var started = Stopwatch.StartNew();
        _logger.LogInformation("SectionParameter: создание проверочных видов начато — видов: {Count}.", rows.Count);

        var existingNames = ListExistingViewNames(document);
        var parameter = CheckViewFilterBuilder.Resolve(document, parameterName, out var resolveReason);
        var outcomes = new List<CheckViewOutcome>(rows.Count);

        using var transaction = new Transaction(document, "SectionParameter: Create check views");
        transaction.Start();

        if (rows.Count > 0)
            progress?.Invoke(new ProgressReport("Подготовка…", 0, rows.Count));

        var processed = 0;
        foreach (var row in rows)
        {
            processed++;

            if (existingNames.Contains(row.ViewName))
            {
                outcomes.Add(new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.AlreadyExists, string.Empty));
                ReportProgress(progress, processed, rows.Count);
                continue;
            }

            var outcome = CreateView(document, parameterName, parameter, resolveReason, row);
            outcomes.Add(outcome);

            // Duplicate form names produce duplicate view names; the first created view wins the
            // name, a failed row creates nothing and must not block its namesake.
            if (outcome.Status is CheckViewOutcomeStatus.Created or CheckViewOutcomeStatus.CreatedWithoutFilter)
                existingNames.Add(row.ViewName);

            ReportProgress(progress, processed, rows.Count);
        }

        // The creation loop is over: the commit is the last phase and Revit can surface a warning
        // dialog here — the bar must not sit at 100% pretending the run is done.
        progress?.Invoke(new ProgressReport("Фиксация изменений…", rows.Count, rows.Count));
        transaction.Commit();

        // Revit can resolve a failure with a rollback instead of throwing: no view persisted, so
        // no outcome may keep its success status.
        if (transaction.GetStatus() != TransactionStatus.Committed)
        {
            _logger.LogWarning("SectionParameter: транзакция создания проверочных видов откачена Revit — результаты помечены ошибкой.");
            outcomes = MarkRolledBack(outcomes);
        }

        _logger.LogInformation(
            "SectionParameter: создание проверочных видов завершено за {Elapsed} мс — создано: {Created}, без фильтра: {WithoutFilter}, уже существуют: {AlreadyExists}, ошибок: {Failed}.",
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
        IReadOnlyList<CheckViewPlanRow> rows,
        Action<ProgressReport>? progress = null)
    {
        var started = Stopwatch.StartNew();
        _logger.LogInformation("SectionParameter: открытие проверочных видов начато — видов: {Count}.", rows.Count);

        var viewsByName = new Dictionary<string, View>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in uiDocument.Document.CollectElements().OfClass<View>().ToElements().Cast<View>())
        {
            if (!viewsByName.TryGetValue(view.Name, out var existing) || Rank(view) < Rank(existing))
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
            "SectionParameter: открытие проверочных видов завершено за {Elapsed} мс — открыто: {Opened}, отсутствуют: {Missing}, ошибок: {Failed}.",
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

    /// <summary>
    ///     The preference among same-named views: a check view is a regular 3D view, its template is
    ///     a 3D view template, and any other view type carrying the name is the last resort. A
    ///     schedule named like the check view must not win, or «Открыть» would activate it instead.
    /// </summary>
    private static int Rank(View view) => view switch
    {
        View3D { IsTemplate: false } => 0,
        View3D => 1,
        _ => 2
    };

    private CheckViewOutcome OpenView(UIDocument uiDocument, string key, View view)
    {
        try
        {
            uiDocument.RequestViewChange(view);
            return new CheckViewOutcome(key, CheckViewOutcomeStatus.Opened, string.Empty);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "SectionParameter: не удалось открыть вид «{ViewName}».", view.Name);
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
            var view = CreateEmptyView(document, familyTypeId, row);

            // Marked after CreateEmptyView detached the default template, so its controlled
            // parameters cannot block the write; the plugin's own template is marked explicitly
            // in ApplyFilterAndTemplate.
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
                subTransaction.Commit();
                return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.CreatedWithoutFilter, reason);
            }

            ApplyFilterAndTemplate(document, view, filter, row);

            subTransaction.Commit();
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Created, string.Empty);
        }
        catch (Exception exception)
        {
            subTransaction.RollBack();
            _logger.LogError(exception, "SectionParameter: не удалось создать проверочный вид «{ViewName}».", row.ViewName);
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Failed, exception.Message);
        }
    }

    private static View CreateEmptyView(Document document, ElementId familyTypeId, CheckViewPlanRow row)
    {
        var view = View3D.CreateIsometric(document, familyTypeId);
        view.Name = row.ViewName;

        // The check view shows only the host model: linked files and scope boxes are hidden. The
        // project's default 3D view template (applied to the fresh view by Revit) may show them,
        // so its overrides are dropped first — the hides below then become the view's own
        // settings, carried into the plugin's template at the end.
        view.ViewTemplateId = ElementId.InvalidElementId;
        view.SetCategoryHidden(BuiltInCategory.OST_RvtLinks.ToElementId(), true);
        view.SetCategoryHidden(BuiltInCategory.OST_VolumeOfInterest.ToElementId(), true);
        return view;
    }

    private void ApplyFilterAndTemplate(Document document, View view, ParameterFilterElement filter, CheckViewPlanRow row)
    {
        view.AddFilter(filter.Id);

        // The inverse rule passes the elements whose parameter differs from the form's name; hiding
        // the passed elements leaves only this form's elements visible.
        view.SetFilterVisibility(filter.Id, false);

        // The filter covers its own categories only: every other model category would still be
        // shown, so it is hidden on the view. Together the two steps show the filter's categories
        // and, inside them, only the elements carrying the form's name.
        HideCategoriesOutsideFilter(document, view, filter);

        // The template inherits the filter and its visibility from the view; assigning it back
        // makes the view template-driven, so the form's filter can be reused for other views.
        var template = view.CreateViewTemplate();
        template.Name = row.TemplateName;
        CheckGroupMarker.Mark(document, template);
        view.ViewTemplateId = template.Id;
    }

    /// <summary>
    ///     Hides every model category the filter does not cover: a view filter only affects its own
    ///     category set, so without this step the other model categories would stay visible.
    /// </summary>
    private static void HideCategoriesOutsideFilter(Document document, View view, ParameterFilterElement filter)
    {
        var filterCategories = new HashSet<ElementId>(filter.GetCategories());
        foreach (var category in document.Settings.Categories.EnumerateValues())
        {
            if (category.CategoryType != CategoryType.Model || filterCategories.Contains(category.Id)) continue;

            // Some categories cannot be hidden in a given view type; hiding them would throw.
            if (!view.CanCategoryBeHidden(category.Id)) continue;
            view.SetCategoryHidden(category.Id, true);
        }
    }

    /// <summary>
    ///     Turns every creation outcome into a failure after Revit rolled the batch transaction back:
    ///     nothing persisted, so no outcome may keep its success status. «Already exists» outcomes
    ///     keep their status — the views they report predate the rolled-back batch.
    /// </summary>
    private static List<CheckViewOutcome> MarkRolledBack(List<CheckViewOutcome> outcomes)
    {
        var rolledBack = new List<CheckViewOutcome>(outcomes.Count);
        foreach (var outcome in outcomes)
        {
            if (outcome.Status is CheckViewOutcomeStatus.Created or CheckViewOutcomeStatus.CreatedWithoutFilter)
            {
                rolledBack.Add(new CheckViewOutcome(outcome.Key, CheckViewOutcomeStatus.Failed, "Транзакция откачена Revit"));
                continue;
            }

            rolledBack.Add(outcome);
        }

        return rolledBack;
    }

    /// <summary>
    ///     Deletes the same-named view template left behind by a deleted check view, so the new
    ///     template can be rebuilt from the form's current name. The template carries the plugin's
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

        _logger.LogWarning("SectionParameter: удаляю шаблон вида «{TemplateName}» перед пересозданием проверочного вида.", templateName);
        document.Delete(stale.Id);
    }

    /// <summary>
    ///     Deletes the same-named filter left behind by a deleted check view, so the new view's
    ///     filter can be rebuilt from the form's current name. The filter carries the plugin's
    ///     view-name convention and is managed by the plugin.
    /// </summary>
    internal void RemoveStaleFilter(Document document, string viewName)
    {
        var stale = document.CollectElements()
            .OfClass<ParameterFilterElement>()
            .ToElements()
            .FirstOrDefault(filter => string.Equals(filter.Name, viewName, StringComparison.OrdinalIgnoreCase));
        if (stale is null) return;

        _logger.LogWarning("SectionParameter: удаляю фильтр «{FilterName}» перед пересозданием вида.", viewName);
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
