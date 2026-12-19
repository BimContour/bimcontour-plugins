using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Core.Planning;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.Services;

/// <summary>
///     The per-row creation pipeline of <see cref="LevelViewService" />: resolves the level parameter,
///     creates the view of the tab's kind, configures the template copy and the isolation filter.
/// </summary>
public sealed partial class LevelViewService
{
    /// <summary>
    ///     Resolves the level parameter once per batch. An empty name skips the category scan entirely:
    ///     the views are still created, just without the isolation filter.
    /// </summary>
    private static CheckViewFilterBuilder.ResolvedFilterParameter? ResolveParameter(
        Document document,
        string parameterName,
        out string reason)
    {
        if (string.IsNullOrWhiteSpace(parameterName))
        {
            reason = EmptyParameterReason;
            return null;
        }

        return CheckViewFilterBuilder.Resolve(document, parameterName, out reason);
    }

    private CreationContext CreateContext(
        Document document,
        LevelViewKind kind,
        View? template,
        string parameterName,
        bool applyFilter)
    {
        // With the filter switched off the parameter is neither resolved nor reported on: the user
        // deliberately asked for template-only views, so there is nothing to explain.
        CheckViewFilterBuilder.ResolvedFilterParameter? parameter = null;
        var resolveReason = string.Empty;
        if (applyFilter) parameter = ResolveParameter(document, parameterName, out resolveReason);

        return new CreationContext
        {
            Document = document,
            Kind = kind,
            Template = template,
            ControlsFilters = template is not null && TemplateControlsFilters(template),
            ApplyFilter = applyFilter,
            ParameterName = parameterName,
            Parameter = parameter,
            ResolveReason = resolveReason,
            ExistingNames = _checkViews.ListExistingViewNames(document)
        };
    }

    private IReadOnlyList<CheckViewOutcome> CreateAllRows(
        CreationContext context,
        IReadOnlyList<LevelViewPlanRow> rows,
        Action<ProgressReport>? progress)
    {
        if (rows.Count > 0)
            progress?.Invoke(new ProgressReport("Подготовка…", 0, rows.Count));

        var outcomes = new List<CheckViewOutcome>(rows.Count);
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            outcomes.Add(CreateRowOutcome(context, row));
            progress?.Invoke(new ProgressReport($"Виды: {index + 1}/{rows.Count}", index + 1, rows.Count));
        }

        return outcomes;
    }

    private CheckViewOutcome CreateRowOutcome(CreationContext context, LevelViewPlanRow row)
    {
        if (context.ExistingNames.Contains(row.ViewName))
        {
            var unfiltered = context.ApplyFilter
                ? FindUnfilteredView(context.Document, context.Kind, row.ViewName)
                : null;
            if (unfiltered is null)
                return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.AlreadyExists, string.Empty);

            _logger.LogInformation(
                "LevelParameter: вид «{ViewName}» существует без фильтра — добавляю фильтр.",
                row.ViewName);
            return UpgradeView(context, unfiltered, row);
        }

        var outcome = CreateView(context, row);

        // Duplicate level names produce duplicate view names; the first created view wins the name,
        // a failed row creates nothing and must not block its namesake.
        if (outcome.Status is CheckViewOutcomeStatus.Created or CheckViewOutcomeStatus.CreatedWithoutFilter)
            context.ExistingNames.Add(row.ViewName);

        return outcome;
    }

    private CheckViewOutcome CreateView(CreationContext context, LevelViewPlanRow row)
    {
        // One row's failure rolls back only its own view, not the whole batch.
        using var subTransaction = new SubTransaction(context.Document);
        subTransaction.Start();
        try
        {
            // The stale filter and template copy go before the fresh filter is built: the fresh one
            // takes the same name, so a delayed cleanup would delete it.
            RemoveStaleArtifacts(context, row);

            var reason = context.ResolveReason;
            ParameterFilterElement? filter = null;
            if (context.ApplyFilter && context.Parameter is not null)
                filter = CheckViewFilterBuilder.Build(context.Document, context.ParameterName, context.Parameter, row, out reason);

            var view = CreateViewOfKind(context.Document, context.Kind, row, out var kindReason);
            if (view is null)
            {
                subTransaction.RollBack();
                return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Failed, kindReason);
            }

            var outcome = ConfigureView(context, view, row, filter, reason);
            subTransaction.Commit();

            if (outcome.Status == CheckViewOutcomeStatus.CreatedWithoutFilter)
                _logger.LogWarning(
                    "LevelParameter: вид «{ViewName}» создан без фильтра — фильтр не построен: {Reason}",
                    row.ViewName,
                    outcome.Message);

            return outcome;
        }
        catch (Exception exception)
        {
            subTransaction.RollBack();
            _logger.LogError(exception, "LevelParameter: не удалось создать вид «{ViewName}».", row.ViewName);
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Failed, exception.Message);
        }
    }

    /// <summary>
    ///     The row's outcome when a view with its name already exists: a level view left without a
    ///     filter by an earlier run receives the filter and its template copy; a filtered view and a
    ///     view outside the plugin's shape are reported as already existing and left untouched.
    /// </summary>
    private CheckViewOutcome UpgradeView(CreationContext context, View view, LevelViewPlanRow row)
    {
        using var subTransaction = new SubTransaction(context.Document);
        subTransaction.Start();
        try
        {
            // The stale filter and template copy go before the fresh filter is built: the fresh one
            // takes the same name, so a delayed cleanup would delete it.
            RemoveStaleArtifacts(context, row);

            var reason = context.ResolveReason;
            ParameterFilterElement? filter = null;
            if (context.Parameter is not null)
                filter = CheckViewFilterBuilder.Build(context.Document, context.ParameterName, context.Parameter, row, out reason);
            if (filter is null)
            {
                subTransaction.RollBack();
                _logger.LogWarning(
                    "LevelParameter: вид «{ViewName}» остаётся без фильтра — фильтр не построен: {Reason}",
                    row.ViewName,
                    reason);
                return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.AlreadyExists, reason);
            }

            AssignTemplate(context, view, filter, row.ViewName);
            subTransaction.Commit();
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Created, string.Empty);
        }
        catch (Exception exception)
        {
            subTransaction.RollBack();
            _logger.LogError(exception, "LevelParameter: не удалось добавить фильтр к виду «{ViewName}».", row.ViewName);
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Failed, exception.Message);
        }
    }

    /// <summary>
    ///     The existing level view with the planned name when it carries no view filter — the shape a
    ///     view left without a filter by an earlier run has; any other view returns
    ///     <see langword="null" /> and stays untouched.
    /// </summary>
    private static View? FindUnfilteredView(Document document, LevelViewKind kind, string viewName)
    {
        var viewType = kind == LevelViewKind.FloorPlan ? ViewType.FloorPlan : ViewType.ThreeD;
        return document.CollectElements()
            .OfClass<View>()
            .ToElements()
            .Cast<View>()
            .FirstOrDefault(view => !view.IsTemplate
                && view.ViewType == viewType
                && string.Equals(view.Name, viewName, StringComparison.OrdinalIgnoreCase)
                && view.GetFilters().Count == 0);
    }

    private CheckViewOutcome ConfigureView(
        CreationContext context,
        View view,
        LevelViewPlanRow row,
        ParameterFilterElement? filter,
        string reason)
    {
        // The view is created under a temporary unique name and renamed last, so Revit never
        // suffixes the final name at creation time (the ModelInitializator's ViewBuilder pattern).
        view.Name = StubName();

        // Marked while the view is still template-less; the template copy is marked explicitly
        // below, because assigning a template applies its controlled parameters and would
        // overwrite the mark the copy would otherwise inherit.
        CheckGroupMarker.Mark(context.Document, view);

        AssignTemplate(context, view, filter, row.ViewName);
        view.Name = row.ViewName;

        // A switched-off filter is a deliberate choice, not a missing capability: the row reports a
        // plain success. The template copy exists only to carry the filter, so the template-only
        // path above never creates one.
        if (!context.ApplyFilter) return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Created, string.Empty);

        return filter is null
            ? new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.CreatedWithoutFilter, reason)
            : new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Created, string.Empty);
    }

    /// <summary>
    ///     Assigns the chosen template (if any) and the isolation filter to the fresh view. Without a
    ///     template the view is created like a check view: the filter alone, hidden, so only the
    ///     level's elements stay visible. A template that controls the filters hides any filter added
    ///     to the view, so the view then gets a copy of the template with the filter inside; the
    ///     user's template stays untouched.
    /// </summary>
    private void AssignTemplate(CreationContext context, View view, ParameterFilterElement? filter, string viewName)
    {
        // A template copy left behind by a deleted view of this name must go in every path: the
        // new view is either created without a template or gets a fresh copy.
        RemoveStaleTemplateCopy(context.Document, LevelViewPlanBuilder.TemplateCopyNameFor(viewName));

        if (context.Template is null)
        {
            // No template chosen — the view gets only the default isolation filter.
            if (filter is null) return;

            view.AddFilter(filter.Id);
            view.SetFilterVisibility(filter.Id, false);
            return;
        }

        if (filter is null || !context.ControlsFilters)
        {
            view.ViewTemplateId = context.Template.Id;
            if (filter is null) return;

            view.AddFilter(filter.Id);
            view.SetFilterVisibility(filter.Id, false);
            return;
        }

        var copyName = LevelViewPlanBuilder.TemplateCopyNameFor(viewName);

        // Revit rejects View.Duplicate on a view template, so the copy is built from the view: the
        // user's template is assigned and a regeneration applies its parameters to the view (they
        // propagate only after a regeneration, not immediately). The template is then detached —
        // the view keeps the applied values — and the result is captured as a template, the
        // check-view pattern of this module.
        view.ViewTemplateId = context.Template.Id;
        context.Document.Regenerate();
        view.ViewTemplateId = ElementId.InvalidElementId;
        view.AddFilter(filter.Id);
        // The rule is inverted (parameter differs from the level's value), so hiding the matches
        // leaves only this level's elements visible.
        view.SetFilterVisibility(filter.Id, false);

        var copy = view.CreateViewTemplate();
        copy.Name = copyName;
        CheckGroupMarker.Mark(context.Document, copy);
        view.ViewTemplateId = copy.Id;
    }

    /// <summary>
    ///     Whether the template controls the V/G filters. A view under such a template ignores its own
    ///     filters, so the plugin must put the filter into a template copy instead.
    /// </summary>
    private static bool TemplateControlsFilters(View template)
    {
        var filtersParameter = BuiltInParameter.VIS_GRAPHICS_FILTERS.ToElementId();
        return !template.GetNonControlledTemplateParameterIds().Contains(filtersParameter);
    }

    /// <summary>
    ///     Deletes the plugin-managed filter and template copy left behind by a deleted view of the
    ///     same name, so both are rebuilt from the level's current value. The cleanup runs before the
    ///     fresh filter is created: the fresh one takes the same name.
    /// </summary>
    private void RemoveStaleArtifacts(CreationContext context, LevelViewPlanRow row)
    {
        RemoveStaleTemplateCopy(context.Document, LevelViewPlanBuilder.TemplateCopyNameFor(row.ViewName));
        _checkViews.RemoveStaleFilter(context.Document, row.ViewName);
    }

    /// <summary>
    ///     Deletes the same-named template copy left behind by a deleted level view, so the copy can be
    ///     rebuilt from the template's current settings. The copy carries the plugin's name convention
    ///     and is managed by the plugin; views that still use it lose the assignment.
    /// </summary>
    private void RemoveStaleTemplateCopy(Document document, string copyName)
    {
        var stale = document.CollectElements()
            .OfClass<View>()
            .ToElements()
            .Cast<View>()
            .FirstOrDefault(view => view.IsTemplate && string.Equals(view.Name, copyName, StringComparison.OrdinalIgnoreCase));
        if (stale is null) return;

        _logger.LogWarning("LevelParameter: удаляю копию шаблона «{TemplateName}» перед пересозданием вида.", copyName);
        document.Delete(stale.Id);
    }

    /// <summary>
    ///     Creates the view of the tab's kind: a floor plan on the row's level, or an isometric 3D
    ///     view. Returns null with a reason when the document lacks the view type or the level.
    /// </summary>
    private static View? CreateViewOfKind(Document document, LevelViewKind kind, LevelViewPlanRow row, out string reason)
    {
        reason = string.Empty;

        if (kind == LevelViewKind.ThreeD)
        {
            var threeDTypeId = FamilyTypeId(document, ViewFamily.ThreeDimensional);
            if (threeDTypeId == ElementId.InvalidElementId)
            {
                reason = "В документе нет типа вида «3D».";
                return null;
            }

            return View3D.CreateIsometric(document, threeDTypeId);
        }

        var planTypeId = FamilyTypeId(document, ViewFamily.FloorPlan);
        if (planTypeId == ElementId.InvalidElementId)
        {
            reason = "В документе нет типа вида «План этажа».";
            return null;
        }

        // The row's key is the level's unique id (the same key the fill settings use).
        if (document.GetElement(row.Key) is not Level level)
        {
            reason = $"Уровень «{row.LevelName}» не найден — план не создан.";
            return null;
        }

        return ViewPlan.Create(document, planTypeId, level.Id);
    }

    private static string StubName() => "__bimcontour_" + Guid.NewGuid().ToString("N");

    /// <summary>
    ///     The document's view family type of the given family, or the invalid id when it has none.
    /// </summary>
    private static ElementId FamilyTypeId(Document document, ViewFamily family)
    {
        var familyType = document.CollectElements()
            .OfClass<ViewFamilyType>()
            .ToElements()
            .Cast<ViewFamilyType>()
            .FirstOrDefault(candidate => candidate.ViewFamily == family);

        return familyType?.Id ?? ElementId.InvalidElementId;
    }

}
