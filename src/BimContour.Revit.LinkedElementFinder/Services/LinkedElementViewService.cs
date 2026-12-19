using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.LinkedElementFinder.Core.Geometry;
using BimContour.Revit.LinkedElementFinder.Core.Naming;
using BimContour.Revit.LinkedElementFinder.Core.Results;
using BimContour.Revit.LinkedElementFinder.Services.Abstractions;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LinkedElementFinder.Services;

/// <summary>
///     Shows the found elements in the plugin's 3D view: creates or reuses the view, fits the section
///     box around the elements (union for a multi-element search), places the camera, hides the links
///     that are not involved, optionally isolates the found categories, marks the view for the
///     Project Browser and activates it zoomed to the box.
/// </summary>
public sealed class LinkedElementViewService : ILinkedElementViewService
{
    private const string DefaultViewName = "Поиск в связях";

    /// <summary>The camera distance as a multiple of the section box diagonal.</summary>
    private const double CameraDistanceFactor = 1.25;

    private readonly LinkedElementLocator _locator;
    private readonly ILogger<LinkedElementViewService> _logger;

    /// <summary>
    ///     The categories this service hid in each view (keyed by view id), so a later run can show
    ///     them again instead of leaving the view permanently stripped.
    /// </summary>
    private readonly Dictionary<long, HashSet<long>> _hiddenCategories = new();

    /// <summary>Creates the service.</summary>
    public LinkedElementViewService(LinkedElementLocator locator, ILogger<LinkedElementViewService> logger)
    {
        _locator = locator;
        _logger = logger;
    }

    /// <inheritdoc />
    public ViewShowResult Show(UIApplication uiApplication, IReadOnlyList<LinkedSearchRow> rows, AppSettings settings)
    {
        var uiDocument = uiApplication.ActiveUIDocument;
        if (uiDocument is null) return ViewShowResult.Failed("Нет активного документа.");

        var document = uiDocument.Document;
        var showable = rows.Where(row => row.HasBounds).ToList();
        if (showable.Count == 0)
            return ViewShowResult.Failed("У найденных элементов нет пригодной геометрии — показать в 3D нечего.");

        var padding = Math.Max(0, settings.SectionBoxPaddingMm) * LinkedElementFinderConstants.MillimetersToFeet;
        var minimumExtent = Math.Max(0, settings.MinimumSectionExtentMm) * LinkedElementFinderConstants.MillimetersToFeet;

        return settings.OneViewPerElement
            ? ShowPerElement(uiDocument, document, showable, settings, padding, minimumExtent)
            : ShowTogether(uiDocument, document, showable, settings, padding, minimumExtent);
    }

    /// <summary>One shared view: its section box is the union of every found element.</summary>
    private ViewShowResult ShowTogether(
        UIDocument uiDocument,
        Document document,
        IReadOnlyList<LinkedSearchRow> showable,
        AppSettings settings,
        double padding,
        double minimumExtent)
    {
        var sectionBox = SectionBoxFitter.Fit(SectionBoxFitter.Union(showable.Select(row => row.Bounds)), padding, minimumExtent);
        if (sectionBox.IsEmpty || !sectionBox.IsValid)
            return ViewShowResult.Failed("Не удалось построить секционный бокс вокруг найденных элементов.");

        View3D view;
        try
        {
            var views = new ViewDirectory(document);
            using var transaction = new Transaction(document, LinkedElementFinderConstants.TransactionName);
            transaction.Start();

            view = views.Ensure(document, settings, row: null);
            ConfigureView(document, view, sectionBox, showable, settings);
            views.Remember(view);
            transaction.Commit();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "LinkedElementFinder: не удалось подготовить 3D-вид.");
            return ViewShowResult.Failed("Не удалось создать 3D-вид: " + exception.Message);
        }

        return Activate(uiDocument, view, sectionBox, settings, view.Name);
    }

    /// <summary>One view per found element, each fitted to its own element.</summary>
    private ViewShowResult ShowPerElement(
        UIDocument uiDocument,
        Document document,
        IReadOnlyList<LinkedSearchRow> showable,
        AppSettings settings,
        double padding,
        double minimumExtent)
    {
        var shown = new List<(View3D View, Bounds3 Box)>();

        try
        {
            var views = new ViewDirectory(document);
            foreach (var row in showable)
            {
                var sectionBox = SectionBoxFitter.Fit(row.Bounds, padding, minimumExtent);
                if (sectionBox.IsEmpty || !sectionBox.IsValid) continue;

                using var transaction = new Transaction(document, LinkedElementFinderConstants.TransactionName);
                transaction.Start();

                var view = views.Ensure(document, settings, row);
                ConfigureView(document, view, sectionBox, new[] { row }, settings);
                views.Remember(view);
                transaction.Commit();

                shown.Add((view, sectionBox));
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "LinkedElementFinder: не удалось подготовить 3D-виды по элементам.");
            if (shown.Count == 0) return ViewShowResult.Failed("Не удалось создать 3D-вид: " + exception.Message);
        }

        if (shown.Count == 0)
            return ViewShowResult.Failed("Не удалось построить секционный бокс ни для одного найденного элемента.");

        var name = shown.Count == 1
            ? shown[0].View.Name
            : $"{shown[0].View.Name} и ещё {shown.Count - 1}";

        return Activate(uiDocument, shown[0].View, shown[0].Box, settings, name);
    }

    private ViewShowResult Activate(UIDocument uiDocument, View3D view, Bounds3 sectionBox, AppSettings settings, string viewName)
    {
        if (!settings.OpenViewAfterSearch) return ViewShowResult.Shown(viewName);

        try
        {
            uiDocument.ActiveView = view;
            uiDocument.RefreshActiveView();
            TryZoom(uiDocument, view, sectionBox);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "LinkedElementFinder: вид «{ViewName}» создан, но не открыт.", viewName);
            return new ViewShowResult(true, viewName, "Вид создан, но открыть его не удалось: " + exception.Message);
        }

        return ViewShowResult.Shown(viewName);
    }

    /// <summary>Applies everything a search view needs, inside the caller's transaction.</summary>
    private void ConfigureView(
        Document document,
        View3D view,
        Bounds3 sectionBox,
        IReadOnlyList<LinkedSearchRow> showable,
        AppSettings settings)
    {
        view.SetSectionBox(new BoundingBoxXYZ
        {
            Min = LinkedElementLocator.ToXyz(sectionBox.Min),
            Max = LinkedElementLocator.ToXyz(sectionBox.Max)
        });

        TrySetCamera(view, sectionBox);
        TryUpdateLinkVisibility(document, view, showable, settings.HideOtherLinks);
        TryApplyCategoryIsolation(document, view, showable, settings.IsolateCategory);
        CheckGroupMarker.Mark(document, view);
    }

    /// <summary>Places the camera so the whole section box is in frame; a failure keeps Revit's own camera.</summary>
    private void TrySetCamera(View3D view, Bounds3 sectionBox)
    {
        try
        {
            var orientation = view.GetOrientation();
            var eye = CameraFit.ComputeEye(
                sectionBox,
                LinkedElementLocator.ToPoint3(orientation.ForwardDirection),
                LinkedElementLocator.ToPoint3(orientation.UpDirection),
                CameraDistanceFactor);

            if (eye.Length <= 0) return;

            view.SetOrientation(new ViewOrientation3D(
                LinkedElementLocator.ToXyz(eye),
                orientation.UpDirection,
                orientation.ForwardDirection));
        }
        catch (Exception exception)
        {
            // A perspective view rejects orientation changes; the section box already frames the element.
            _logger.LogDebug(exception, "LinkedElementFinder: камера 3D-вида не изменена.");
        }
    }

    /// <summary>
    ///     Keeps only the links involved in the result visible: the target instances are shown again
    ///     (a previous run may have hidden them, or the user turned the setting off) and the rest are
    ///     hidden. Best effort: a link that cannot be toggled in this view is skipped.
    /// </summary>
    private void TryUpdateLinkVisibility(
        Document document,
        View3D view,
        IReadOnlyList<LinkedSearchRow> showable,
        bool hideOtherLinks)
    {
        var targetTypeIds = new HashSet<long>();
        foreach (var row in showable)
        {
            if (row.IsHostDocument) continue;
            if (LinkedElementLocator.TryParseLinkTypeId(row.SourceKey, out var typeId)) targetTypeIds.Add(typeId);
        }

        foreach (var instance in document.CollectElements().OfClass<RevitLinkInstance>().ToElements().Cast<RevitLinkInstance>())
        {
            var typeId = instance.GetTypeId()?.ToLong() ?? 0;
            var shouldHide = hideOtherLinks && !targetTypeIds.Contains(typeId);

            try
            {
                if (shouldHide)
                {
                    if (!instance.CanBeHidden(view)) continue;
                    view.HideElements(new List<ElementId> { instance.Id });
                }
                else
                {
                    view.UnhideElements(new List<ElementId> { instance.Id });
                }
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "LinkedElementFinder: видимость связи {LinkId} не изменена в 3D-виде.", instance.Id.ToLong());
            }
        }
    }

    /// <summary>
    ///     Shows only the categories of the found elements and hides the rest of the model categories.
    ///     The links category always stays visible — hiding <c>OST_RvtLinks</c> would hide the found
    ///     element itself. Only the categories this service hid are restored, so a manual V/G change in
    ///     the view is not undone by a later run. Best effort: a category that cannot be toggled is
    ///     skipped.
    /// </summary>
    private void TryApplyCategoryIsolation(
        Document document,
        View3D view,
        IReadOnlyList<LinkedSearchRow> showable,
        bool isolate)
    {
        var viewKey = view.Id.ToLong();
        _hiddenCategories.TryGetValue(viewKey, out var previously);
        var hiddenNow = new HashSet<long>();

        if (isolate)
        {
            var targetCategoryIds = TargetCategoryIds(document, showable);
            var linksCategoryId = BuiltInCategory.OST_RvtLinks.ToElementId().ToLong();

            foreach (var category in document.Settings.Categories.Cast<Category>())
            {
                if (category.CategoryType != CategoryType.Model) continue;

                var categoryValue = category.Id.ToLong();
                if (categoryValue == linksCategoryId) continue;

                var shouldHide = !targetCategoryIds.Contains(categoryValue);
                try
                {
                    view.SetCategoryHidden(category.Id, shouldHide);
                    if (shouldHide) hiddenNow.Add(categoryValue);
                }
                catch (Exception exception)
                {
                    _logger.LogDebug(exception, "LinkedElementFinder: категория «{CategoryName}» не переключена в 3D-виде.", category.Name);
                }
            }
        }
        else if (previously is { Count: > 0 })
        {
            foreach (var category in document.Settings.Categories.Cast<Category>())
            {
                if (!previously.Contains(category.Id.ToLong())) continue;

                try
                {
                    view.SetCategoryHidden(category.Id, false);
                }
                catch (Exception exception)
                {
                    _logger.LogDebug(exception, "LinkedElementFinder: категория «{CategoryName}» не показана в 3D-виде.", category.Name);
                }
            }
        }

        _hiddenCategories[viewKey] = hiddenNow;
    }

    private HashSet<long> TargetCategoryIds(Document document, IReadOnlyList<LinkedSearchRow> showable)
    {
        var ids = new HashSet<long>();
        foreach (var row in showable)
        {
            try
            {
                var context = _locator.Resolve(document, row.SourceKey);
                var element = context is null ? null : FindElement(context, row.ElementId);
                var categoryId = element?.Category?.Id;
                if (categoryId is not null && categoryId != ElementId.InvalidElementId) ids.Add(categoryId.ToLong());
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "LinkedElementFinder: категория элемента {ElementId} не определена.", row.ElementId);
            }
        }

        return ids;
    }

    private static Element? FindElement(SourceContext context, long elementId)
    {
        if (!ElementIdCompat.TryCreate(elementId, out var revitId, out _) || revitId is null) return null;

        try
        {
            return context.Document.GetElement(revitId);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Zooms the open 3D view to the section box, so the element fills the window.</summary>
    private void TryZoom(UIDocument uiDocument, View3D view, Bounds3 sectionBox)
    {
        try
        {
            var uiView = uiDocument.GetOpenUIViews().FirstOrDefault(candidate => candidate.ViewId == view.Id);
            uiView?.ZoomAndCenterRectangle(
                LinkedElementLocator.ToXyz(sectionBox.Min),
                LinkedElementLocator.ToXyz(sectionBox.Max));
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "LinkedElementFinder: вид не приближен (секционный бокс уже кадрирует элемент).");
        }
    }

    /// <summary>
    ///     The 3D views of the document plus every view name, so a reused view is found by its name and a
    ///     new one gets a name that is unique among all views (Revit rejects a duplicate name across
    ///     plans, sheets and 3D views alike).
    /// </summary>
    private sealed class ViewDirectory
    {
        private readonly List<View3D> _threeDimensional;
        private readonly HashSet<string> _names;

        public ViewDirectory(Document document)
        {
            var views = document.CollectElements().OfClass<View>().ToElements().Cast<View>().ToList();
            _threeDimensional = views.OfType<View3D>().Where(view => !view.IsTemplate).ToList();
            _names = new HashSet<string>(views.Select(view => view.Name), StringComparer.OrdinalIgnoreCase);
        }

        public View3D Ensure(Document document, AppSettings settings, LinkedSearchRow? row)
        {
            var baseName = ViewNameBuilder.Sanitize(string.IsNullOrWhiteSpace(settings.ViewName) ? DefaultViewName : settings.ViewName);
            if (baseName.Length == 0) baseName = DefaultViewName;

            var candidate = row is null ? baseName : ViewNameBuilder.Build(baseName, row.SourceName, row.ElementId);
            if (candidate.Length == 0) candidate = DefaultViewName;

            // Reuse by the final name in both modes: a repeated search must focus the existing view
            // instead of piling up «… (2)», «… (3)» copies.
            var existing = _threeDimensional.FirstOrDefault(view => string.Equals(view.Name, candidate, StringComparison.OrdinalIgnoreCase));
            if (existing is not null) return existing;

            var familyType = document.CollectElements().OfClass<ViewFamilyType>().ToElements().Cast<ViewFamilyType>()
                .FirstOrDefault(candidateType => candidateType.ViewFamily == ViewFamily.ThreeDimensional);
            if (familyType is null)
                throw new InvalidOperationException("В документе нет типа вида «3D».");

            var view = View3D.CreateIsometric(document, familyType.Id);
            view.Name = ViewNameBuilder.EnsureUnique(candidate, _names);
            return view;
        }

        /// <summary>Remembers a freshly created or renamed view, so the next element of the run sees it.</summary>
        public void Remember(View3D view)
        {
            if (!_threeDimensional.Contains(view)) _threeDimensional.Add(view);
            _names.Add(view.Name);
        }
    }
}
