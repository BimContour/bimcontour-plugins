using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ParameterManager.Core.Definitions;

namespace BimContour.Revit.ParameterManager.Services;

/// <summary>
///     Lists the catalogs the transfer UI is configured from: categories, transferable parameter
///     names and filter parameter names.
/// </summary>
internal sealed class ParameterCatalogService
{
    /// <summary>
    ///     The model categories offered by the element filter builder, ordered by display name.
    /// </summary>
    private static readonly BuiltInCategory[] OfferedCategories =
    {
        BuiltInCategory.OST_Walls,
        BuiltInCategory.OST_Floors,
        BuiltInCategory.OST_Ceilings,
        BuiltInCategory.OST_Roofs,
        BuiltInCategory.OST_Windows,
        BuiltInCategory.OST_Doors,
        BuiltInCategory.OST_Columns,
        BuiltInCategory.OST_StructuralColumns,
        BuiltInCategory.OST_StructuralFraming,
        BuiltInCategory.OST_GenericModel,
        BuiltInCategory.OST_Furniture,
        BuiltInCategory.OST_PlumbingFixtures,
        BuiltInCategory.OST_MechanicalEquipment,
        BuiltInCategory.OST_ElectricalFixtures,
        BuiltInCategory.OST_Stairs,
        BuiltInCategory.OST_Railings,
        BuiltInCategory.OST_Casework,
        BuiltInCategory.OST_SpecialityEquipment,
        BuiltInCategory.OST_CurtainWallPanels,
        BuiltInCategory.OST_CurtainWallMullions
    };

    /// <summary>
    ///     Lists the model categories available to the filter builder, as portable
    ///     <c>BuiltInCategory</c> names plus localized display names.
    /// </summary>
    public IReadOnlyList<CategoryOption> ListCategories()
    {
        return OfferedCategories
            .Select(category => new CategoryOption(category.ToString(), category.ToLabel()))
            .OrderBy(option => option.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    ///     Lists the names of parameters available in the document: shared/project parameters from the
    ///     bindings plus instance and type parameters gathered from model instances and their types.
    /// </summary>
    public IReadOnlyList<string> ListParameterNames(Document document)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (definition, _) in document.ParameterBindings.EnumerateEntries())
        {
            // Some binding entries carry no definition; skip them.
            if (definition is null || string.IsNullOrWhiteSpace(definition.Name)) continue;

            names.Add(definition.Name);
        }

        var visitedTypeIds = new HashSet<ElementId>();
        foreach (var element in document.CollectElements().Instances().ToElements())
        {
            foreach (var parameter in element.GetOrderedParameters())
            {
                if (parameter.Definition is null || string.IsNullOrWhiteSpace(parameter.Definition.Name)) continue;

                names.Add(parameter.Definition.Name);
            }

            // Type parameters (e.g. a family's «Код по классификатору») live on the element type,
            // not on the instance; they are offered as sources and targets too. One pass per type
            // is enough — all instances of a type share its parameters.
            var typeId = element.GetTypeId();
            if (typeId == ElementId.InvalidElementId || !visitedTypeIds.Add(typeId)) continue;

            if (typeId.ToElement<Element>(document) is not { } type) continue;

            foreach (var parameter in type.GetOrderedParameters())
            {
                if (parameter.Definition is null || string.IsNullOrWhiteSpace(parameter.Definition.Name)) continue;

                names.Add(parameter.Definition.Name);
            }
        }

        return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    ///     Lists the names offered by the element filter builder: shared/project parameters from the
    ///     bindings plus the basics (name, category, comments, mark). Unlike
    ///     <see cref="ListParameterNames" /> it does not scan model instances, so the list stays
    ///     short even in large models.
    /// </summary>
    public IReadOnlyList<string> ListFilterParameterNames(Document document)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (definition, _) in document.ParameterBindings.EnumerateEntries())
        {
            // Some binding entries carry no definition; skip them.
            if (definition is null || string.IsNullOrWhiteSpace(definition.Name)) continue;

            names.Add(definition.Name);
        }

        foreach (var name in PseudoParameterRules.Names)
            names.Add(name);
        names.Add(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS.ToLabel());
        names.Add(BuiltInParameter.ALL_MODEL_MARK.ToLabel());

        return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
