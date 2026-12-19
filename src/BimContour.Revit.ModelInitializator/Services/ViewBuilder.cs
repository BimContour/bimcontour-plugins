using System;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Builds a <see cref="View" /> from a portable <see cref="ViewDefinition" />. Supports floor/ceiling
///     plans, 3D and drafting views; other kinds throw <see cref="NotSupportedException" />.
/// </summary>
public sealed class ViewBuilder
{
    private readonly PortableKeyResolver _resolver;

    public ViewBuilder(PortableKeyResolver resolver)
    {
        _resolver = resolver;
    }

    /// <summary>
    ///     Creates the view and applies its name, scale and view template. The view is created under
    ///     a temporary unique name and renamed last, so Revit never suffixes the final name at
    ///     creation time.
    /// </summary>
    public View Build(Document document, ViewDefinition definition, string name)
    {
        View view = definition.Kind switch
        {
            ViewKind.FloorPlan => ViewPlan.Create(document, FamilyTypeId(document, ViewFamily.FloorPlan), LevelId(document, definition.Level)),
            ViewKind.CeilingPlan => ViewPlan.Create(document, FamilyTypeId(document, ViewFamily.CeilingPlan), LevelId(document, definition.Level)),
            ViewKind.ThreeD => View3D.CreateIsometric(document, FamilyTypeId(document, ViewFamily.ThreeDimensional)),
            ViewKind.Drafting => ViewDrafting.Create(document, FamilyTypeId(document, ViewFamily.Drafting)),
            _ => throw new NotSupportedException($"View kind '{definition.Kind}' is not supported yet")
        };

        view.Name = StubName();

        if (definition.Scale > 0)
            view.Scale = definition.Scale;

        if (!string.IsNullOrEmpty(definition.ViewTemplate))
        {
            var templateId = _resolver.ViewTemplateId(document, definition.ViewTemplate);
            if (templateId != ElementId.InvalidElementId)
                view.ViewTemplateId = templateId;
        }

        view.Name = name;
        return view;
    }

    /// <summary>
    ///     Creates a concrete view of the same type as the given template, assigns the template and
    ///     names the view. Returns null when the template's view type cannot be recreated simply
    ///     (sections, elevations, legends) or when a required level/family type is missing.
    /// </summary>
    /// <param name="levelId">
    ///     The level plans are created on. When omitted or invalid, the active view's level is used,
    ///     falling back to the document's lowest level.
    /// </param>
    public View? CreateViewFromTemplate(Document document, ElementId templateId, string name, ElementId? levelId = null)
    {
        if (templateId.ToElement(document) is not View template) return null;

        var view = template.ViewType switch
        {
            ViewType.FloorPlan => CreatePlan(document, ViewFamily.FloorPlan, levelId),
            ViewType.CeilingPlan => CreatePlan(document, ViewFamily.CeilingPlan, levelId),
            ViewType.ThreeD => CreateSimple(document, ViewFamily.ThreeDimensional, id => View3D.CreateIsometric(document, id)),
            ViewType.DraftingView => CreateSimple(document, ViewFamily.Drafting, id => ViewDrafting.Create(document, id)),
            _ => null
        };

        if (view is null) return null;

        view.Name = StubName();
        view.ViewTemplateId = templateId;
        view.Name = name;
        return view;
    }

    private static string StubName() => "__bimcontour_" + Guid.NewGuid().ToString("N");

    private static View? CreatePlan(Document document, ViewFamily family, ElementId? levelId)
    {
        var resolvedLevelId = levelId is { } validId && validId != ElementId.InvalidElementId
            ? validId
            : FirstLevelId(document);
        var familyTypeId = FamilyTypeId(document, family);
        if (resolvedLevelId == ElementId.InvalidElementId || familyTypeId == ElementId.InvalidElementId) return null;

        return ViewPlan.Create(document, familyTypeId, resolvedLevelId);
    }

    private static View? CreateSimple(Document document, ViewFamily family, Func<ElementId, View> factory)
    {
        var familyTypeId = FamilyTypeId(document, family);
        return familyTypeId == ElementId.InvalidElementId ? null : factory(familyTypeId);
    }

    private static ElementId FirstLevelId(Document document)
    {
        if (document.ActiveView is ViewPlan plan && plan.GenLevel is { } level)
            return level.Id;

        return document.CollectElements()
            .OfClass<Level>()
            .ToElements()
            .Cast<Level>()
            .OrderBy(candidate => candidate.Elevation)
            .Select(candidate => candidate.Id)
            .FirstOrDefault() ?? ElementId.InvalidElementId;
    }

    private static ElementId FamilyTypeId(Document document, ViewFamily family)
    {
        var familyType = document.CollectElements()
            .OfClass<ViewFamilyType>()
            .Cast<ViewFamilyType>()
            .FirstOrDefault(candidate => candidate.ViewFamily == family);

        return familyType?.Id ?? ElementId.InvalidElementId;
    }

    private static ElementId LevelId(Document document, string name)
    {
        var level = document.CollectElements()
            .OfClass<Level>()
            .ToElements()
            .FirstOrDefault(candidate => candidate.Name == name);

        return level?.Id ?? ElementId.InvalidElementId;
    }
}
