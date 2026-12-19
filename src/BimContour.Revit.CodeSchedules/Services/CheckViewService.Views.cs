using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.CodeSchedules.Core.CheckViews;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     The view-building half of <see cref="CheckViewService" />: one 3D view with its per-category
///     filters, template and category visibility.
/// </summary>
public sealed partial class CheckViewService
{
    /// <summary>
    ///     Creates one row's view together with its filters. The filters are built before the view, so
    ///     a row that still cannot be filtered does not replace the view it was asked to rebuild.
    /// </summary>
    /// <param name="document">The document the view is created in.</param>
    /// <param name="filterBuilder">The filter builder of the batch, with the per-category cache.</param>
    /// <param name="positionCategoryIds">The resolved position categories, or null when unresolved.</param>
    /// <param name="row">The planned check view.</param>
    /// <param name="unfilteredView">
    ///     The existing check view without filters to replace, or <see langword="null" /> for a fresh
    ///     view. The view is deleted only when the filters were actually built.
    /// </param>
    private CheckViewOutcome CreateView(
        Document document,
        CheckViewFilterBuilder filterBuilder,
        IReadOnlyList<ElementId>? positionCategoryIds,
        CheckViewSpec row,
        View? unfilteredView)
    {
        var familyTypeId = ThreeDimensionalFamilyTypeId(document);
        if (familyTypeId == ElementId.InvalidElementId)
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Failed, "В документе нет типа вида «3D».");

        // One row's failure rolls back only its own view, not the whole batch.
        using var subTransaction = new SubTransaction(document);
        subTransaction.Start();
        try
        {
            // The template references the filters, so the stale template goes first: the filters can
            // then be deleted without remaining references. Both are recreated below.
            RemoveStaleTemplate(document, row.TemplateName);
            RemoveStaleFilters(document, row);

            var build = filterBuilder.Build(row, positionCategoryIds);
            if (build.Filters.Count == 0)
            {
                if (unfilteredView is not null)
                {
                    // Nothing to apply — roll the cleanup back, so the existing view stays untouched.
                    // The row keeps «Есть», but its tooltip carries the reason the existing view still
                    // has no filter.
                    subTransaction.RollBack();
                    _logger.LogWarning(
                        "CodeSchedules: вид «{ViewName}» остаётся без фильтра — фильтр не построен: {Reason}",
                        row.ViewName, build.Reason);
                    return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.AlreadyExists, build.Reason);
                }

                var unfiltered = CreateEmptyView(document, familyTypeId, row);
                CheckGroupMarker.Mark(document, unfiltered);
                subTransaction.Commit();
                return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.CreatedWithoutFilter, build.Reason);
            }

            if (unfilteredView is not null)
            {
                _logger.LogWarning(
                    "CodeSchedules: удаляю существующий вид «{ViewName}» (id {ViewId}) без фильтров — пересоздаю с фильтрами.",
                    row.ViewName, unfilteredView.Id.ToLong());
                document.Delete(unfilteredView.Id);

                // The new view reuses the name; some Revit versions may keep the deleted element's
                // name in use until the model is regenerated.
                document.Regenerate();
            }

            var view = CreateEmptyView(document, familyTypeId, row);
            CheckGroupMarker.Mark(document, view);
            ApplyFilterAndTemplate(document, view, build.Filters, row);

            subTransaction.Commit();

            var note = unfilteredView is null
                ? build.Note
                : JoinNotes("Прежний вид без фильтра пересоздан — фильтры применены.", build.Note);
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Created, note);
        }
        catch (Exception exception)
        {
            if (subTransaction.HasStarted()) subTransaction.RollBack();
            _logger.LogError(exception, "CodeSchedules: не удалось создать проверочный вид «{ViewName}».", row.ViewName);
            return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Failed, exception.Message);
        }
    }

    private static View CreateEmptyView(Document document, ElementId familyTypeId, CheckViewSpec row)
    {
        var view = View3D.CreateIsometric(document, familyTypeId);
        view.Name = row.ViewName;

        // The check view shows only the host model: linked files and scope boxes are hidden. The
        // project's default 3D view template (applied to the fresh view by Revit) may show them,
        // so its overrides are dropped first — the hides then become the view's own settings,
        // carried into the plugin's template at the end.
        view.ViewTemplateId = ElementId.InvalidElementId;
        view.SetCategoryHidden(BuiltInCategory.OST_RvtLinks.ToElementId(), true);
        view.SetCategoryHidden(BuiltInCategory.OST_VolumeOfInterest.ToElementId(), true);
        return view;
    }

    /// <summary>
    ///     Applies the view's per-category filters and hands them to the view template. Every filter
    ///     is hidden, so it hides the elements it accepts: the categories outside the position stay
    ///     visible otherwise, so they are hidden as well.
    /// </summary>
    private void ApplyFilterAndTemplate(
        Document document,
        View view,
        IReadOnlyList<ParameterFilterElement> filters,
        CheckViewSpec row)
    {
        foreach (var filter in filters)
        {
            view.AddFilter(filter.Id);

            // The inverse rule passes the elements whose code differs from the position's code;
            // hiding the passed elements leaves only this code's elements visible.
            view.SetFilterVisibility(filter.Id, false);
        }

        // The filters cover their own categories only: every other model category would still be
        // shown, so it is hidden on the view. Together the two steps show the position's categories
        // and, inside them, only the elements carrying the code.
        HideCategoriesOutsideFilters(document, view, filters);

        // The template inherits the filters and their visibility from the view; assigning it back
        // makes the view template-driven, so the code's filters can be reused for other views.
        var template = view.CreateViewTemplate();
        template.Name = row.TemplateName;
        CheckGroupMarker.Mark(document, template);
        view.ViewTemplateId = template.Id;
    }

    /// <summary>
    ///     Hides every model category the filters do not cover: a view filter only affects its own
    ///     category set, so without this step the other model categories would stay visible. The
    ///     position categories left without a filter are hidden here too.
    /// </summary>
    private static void HideCategoriesOutsideFilters(
        Document document,
        View view,
        IReadOnlyList<ParameterFilterElement> filters)
    {
        var filterCategories = new HashSet<ElementId>(filters.SelectMany(filter => filter.GetCategories()));
        foreach (var category in document.Settings.Categories.EnumerateValues())
        {
            if (category.CategoryType != CategoryType.Model || filterCategories.Contains(category.Id)) continue;

            // Some categories cannot be hidden in a given view type; hiding them would throw.
            if (!view.CanCategoryBeHidden(category.Id)) continue;
            view.SetCategoryHidden(category.Id, true);
        }
    }

    /// <summary>
    ///     Deletes the same-named view template left behind by a deleted check view, so the new
    ///     template can be rebuilt from the code's current parameter binding. The template carries
    ///     the plugin's name convention and is managed by the plugin; views that still use it lose
    ///     the assignment.
    /// </summary>
    private void RemoveStaleTemplate(Document document, string templateName)
    {
        var stale = document.CollectElements()
            .OfClass<View>()
            .ToElements()
            .Cast<View>()
            .FirstOrDefault(view => view.IsTemplate && string.Equals(view.Name, templateName, StringComparison.OrdinalIgnoreCase));
        if (stale is null) return;

        _logger.LogWarning("CodeSchedules: удаляю шаблон вида «{TemplateName}» перед пересозданием проверочного вида.", templateName);
        document.Delete(stale.Id);
    }

    /// <summary>
    ///     Deletes the filters left behind by a deleted check view — one per position category — so
    ///     the new view's filters can be rebuilt from the code's current parameter binding. The
    ///     filters carry the plugin's view-name convention and are managed by the plugin.
    /// </summary>
    private void RemoveStaleFilters(Document document, CheckViewSpec row)
    {
        var stale = document.CollectElements()
            .OfClass<ParameterFilterElement>()
            .ToElements()
            .Cast<ParameterFilterElement>()
            .Where(filter => IsFilterOfView(document, filter, row.ViewName))
            .ToList();
        foreach (var filter in stale)
        {
            _logger.LogWarning("CodeSchedules: удаляю фильтр «{FilterName}» перед пересозданием проверочного вида.", filter.Name);
            document.Delete(filter.Id);
        }
    }

    /// <summary>
    ///     Whether the filter belongs to the view: either the exact view name (the naming of the
    ///     previous plugin version, one filter per view) or the builder's «view name — category»
    ///     naming, where the suffix is exactly the name of the filter's single category. The second
    ///     condition keeps a user's own filter with a matching prefix from being deleted.
    /// </summary>
    private static bool IsFilterOfView(Document document, ParameterFilterElement filter, string viewName)
    {
        if (string.Equals(filter.Name, viewName, StringComparison.OrdinalIgnoreCase)) return true;

        var prefix = viewName + CheckViewFilterBuilder.FilterNameSeparator;
        if (!filter.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;

        var categories = filter.GetCategories();
        if (categories.Count != 1) return false;

        var categoryName = Category.GetCategory(document, categories.First())?.Name;
        return categoryName is not null
            && string.Equals(filter.Name.Substring(prefix.Length), categoryName, StringComparison.OrdinalIgnoreCase);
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
