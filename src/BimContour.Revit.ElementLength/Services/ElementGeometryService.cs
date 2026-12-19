using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ElementLength.Core.Definitions;
using BimContour.Revit.ElementLength.Core.Geometry;

namespace BimContour.Revit.ElementLength.Services;

/// <summary>
///     The extracted geometry of one element: the tessellated vertices in millimeters and the total
///     solid volume in mm³, plus the identity fields the results table shows. A model with
///     <see cref="Points" /> under the minimum size reports <see langword="null" /> — the element has
///     no geometry the section can be computed from.
/// </summary>
public sealed class ElementGeometry
{
    public ElementGeometry(
        long elementId,
        string categoryName,
        string elementName,
        string typeName,
        IReadOnlyList<Point3> points,
        double volumeMm3)
    {
        ElementId = elementId;
        CategoryName = categoryName ?? string.Empty;
        ElementName = elementName ?? string.Empty;
        TypeName = typeName ?? string.Empty;
        Points = points ?? throw new ArgumentNullException(nameof(points));
        VolumeMm3 = volumeMm3;
    }

    public long ElementId { get; }

    public string CategoryName { get; }

    public string ElementName { get; }

    /// <summary>The element type's name — the representative the groups table shows.</summary>
    public string TypeName { get; }

    public IReadOnlyList<Point3> Points { get; }

    public double VolumeMm3 { get; }
}

/// <summary>
///     Reads the document catalogs the grouping is configured from and extracts the geometry the
///     section signature is computed from: the element solids (unpacking nested
///     <see cref="GeometryInstance" /> geometry) and the tessellated vertices of their edges.
/// </summary>
public sealed class ElementGeometryService
{
    /// <summary>Fewer vertices than this cannot carry a section — the element counts as «Без геометрии».</summary>
    public const int MinimumPointsPerElement = 6;

    private const int MaximumPointsPerElement = 2500;

    private static readonly BuiltInCategory[] DefaultExcludedBuiltInCategories =
    [
        BuiltInCategory.OST_RvtLinks,
        BuiltInCategory.OST_Grids,
        BuiltInCategory.OST_Levels,
        BuiltInCategory.OST_ImportObjectStyles
    ];

    /// <summary>
    ///     Lists the model categories that have at least one element in the document — the choices
    ///     for the included categories — ordered by name. The built-in noise categories the grouping
    ///     always skips (linked files, grids («Оси»), levels, imported objects) are left out, so the
    ///     form never offers a category the run would silently ignore. One pass over the candidate
    ///     set instead of a query per category, so opening the window never scans the model once
    ///     per category.
    /// </summary>
    public IReadOnlyList<CategoryIdentity> ListCandidateCategories(Document document)
    {
        var modelCategoryIds = ModelCategoryIds(document);
        var excludedIds = DefaultExcludedCategoryIds(document);
        var presentIds = new HashSet<long>();
        foreach (var element in document.CollectElements()
                     .WherePasses(new ElementMulticategoryFilter(modelCategoryIds))
                     .Instances()
                     .ToElements())
        {
            if (element.Category is not null) presentIds.Add(element.Category.Id.ToLong());
        }

        return document.Settings.Categories
            .EnumerateValues()
            .Where(category => category.CategoryType == CategoryType.Model
                               && presentIds.Contains(category.Id.ToLong())
                               && !excludedIds.Contains(category.Id))
            .Select(category => new CategoryIdentity(category.Id.ToLong(), category.Name))
            .OrderBy(identity => identity.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    ///     Element id of the default included category — «Каркас несущий» (structural framing), the
    ///     category of the reference KM models. Empty when the document has no such category.
    /// </summary>
    public IReadOnlyList<long> ListDefaultIncludedCategoryIds(Document document)
    {
        var framing = BuiltInCategory.OST_StructuralFraming.ToCategory(document);
        return framing is null ? Array.Empty<long>() : new[] { framing.Id.ToLong() };
    }

    /// <summary>
    ///     Lists the names of parameters available in the document: shared/project parameters from the
    ///     bindings plus instance/built-in parameters gathered from model instances.
    /// </summary>
    public IReadOnlyList<string> ListParameterNames(Document document)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var definition in document.ParameterBindings.EnumerateKeys())
        {
            if (definition is null || string.IsNullOrWhiteSpace(definition.Name)) continue;

            names.Add(definition.Name);
        }

        var modelCategoryIds = ModelCategoryIds(document);
        foreach (var element in document.CollectElements()
                     .WherePasses(new ElementMulticategoryFilter(modelCategoryIds))
                     .Instances()
                     .ToElements())
        {
            foreach (var parameter in element.GetOrderedParameters())
            {
                if (parameter.Definition is null || string.IsNullOrWhiteSpace(parameter.Definition.Name)) continue;

                names.Add(parameter.Definition.Name);
            }
        }

        return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    ///     The elements the grouping runs over: every instance of the included categories, except
    ///     the built-in noise categories (linked files, grids («Оси»), levels, imported objects) —
    ///     they have no section geometry and are always skipped, without a user-facing setting.
    /// </summary>
    public IReadOnlyList<Element> ResolveCandidates(
        Document document,
        IReadOnlyList<long> includedCategoryIds)
    {
        if (includedCategoryIds.Count == 0) return Array.Empty<Element>();

        var includedIds = includedCategoryIds.Select(id => id.ToElementId()).ToList();
        var excludedIds = DefaultExcludedCategoryIds(document);

        return document.CollectElements()
            .WherePasses(new ElementMulticategoryFilter(includedIds))
            .Instances()
            .ToElements()
            .Where(element => element.Category is null || !excludedIds.Contains(element.Category.Id))
            .ToList();
    }

    /// <summary>
    ///     Extracts the element's geometry: the solids (nested <see cref="GeometryInstance" /> geometry
    ///     unpacked recursively, only solids with faces and volume) and the tessellated edge vertices,
    ///     thinned down to at most <see cref="MaximumPointsPerElement" /> by a uniform stride. Returns
    ///     <see langword="null" /> when fewer than <see cref="MinimumPointsPerElement" /> vertices come
    ///     out.
    /// </summary>
    public ElementGeometry? Extract(Element element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));

        var options = new Options
        {
            ComputeReferences = false,
            IncludeNonVisibleObjects = false
        };

        var geometry = element.get_Geometry(options);
        if (geometry is null) return null;

        var points = new List<Point3>();
        var volumeCubicFeet = 0.0;

        var stack = new Stack<GeometryObject>();
        stack.Push(geometry);
        while (stack.Count > 0)
        {
            switch (stack.Pop())
            {
                case Solid solid:
                    {
                        // KM models often carry solids with inconsistently oriented faces — Revit
                        // reports their volume as negative. The magnitude is the real volume, and the
                        // section math only needs it positive.
                        var volume = Math.Abs(solid.Volume);
                        if (solid.Faces.Size == 0 || volume <= 1e-9) break;

                        volumeCubicFeet += volume;
                        CollectPoints(solid, points);
                        break;
                    }

                case GeometryInstance instance:
                    var instanceGeometry = instance.GetInstanceGeometry();
                    if (instanceGeometry is not null) stack.Push(instanceGeometry);
                    break;

                case GeometryElement geometryElement:
                    foreach (var geometryObject in geometryElement) stack.Push(geometryObject);
                    break;
            }
        }

        if (points.Count < MinimumPointsPerElement) return null;

        // Heavy families tessellate into tens of thousands of vertices; the PCA needs only a
        // representative sample, so the cloud is thinned down to the cap by a uniform stride —
        // the sample stays spread over the whole solid instead of clustering on its first edges.
        points = ThinPoints(points);

        var typeId = element.GetTypeId();
        var typeName = typeId is not null && typeId != ElementId.InvalidElementId
            ? typeId.ToElement<Element>(element.Document)?.Name ?? string.Empty
            : string.Empty;

        return new ElementGeometry(
            element.Id.ToLong(),
            element.Category?.Name ?? string.Empty,
            element.Name,
            typeName,
            points,
            volumeCubicFeet.ToUnit(UnitTypeId.CubicMillimeters));
    }

    private static void CollectPoints(Solid solid, List<Point3> points)
    {
        foreach (var edge in solid.Edges.EnumerateValues())
        {
            foreach (var vertex in edge.Tessellate())
            {
                points.Add(new Point3(vertex.X.ToMillimeters(), vertex.Y.ToMillimeters(), vertex.Z.ToMillimeters()));
            }
        }
    }

    /// <summary>
    ///     Thins the cloud to at most <see cref="MaximumPointsPerElement" /> vertices by a uniform
    ///     stride over the collected order, so the kept points stay distributed across the solid.
    /// </summary>
    private static List<Point3> ThinPoints(List<Point3> points)
    {
        if (points.Count <= MaximumPointsPerElement) return points;

        var stride = (int)Math.Ceiling((double)points.Count / MaximumPointsPerElement);
        var thinned = new List<Point3>(MaximumPointsPerElement);
        for (var index = 0; index < points.Count; index += stride)
            thinned.Add(points[index]);

        return thinned;
    }

    /// <summary>
    ///     Element ids of the document's built-in noise categories (linked files, grids («Оси»),
    ///     levels, imported objects), resolved against this document.
    /// </summary>
    private static HashSet<ElementId> DefaultExcludedCategoryIds(Document document)
    {
        return new HashSet<ElementId>(DefaultExcludedBuiltInCategories
            .Select(builtInCategory => builtInCategory.ToCategory(document))
            .Where(category => category is not null)
            .Select(category => category!.Id));
    }

    private static List<ElementId> ModelCategoryIds(Document document)
    {
        return document.Settings.Categories
            .EnumerateValues()
            .Where(category => category.CategoryType == CategoryType.Model)
            .Select(category => category.Id)
            .ToList();
    }
}
