using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ElementArea.Localization;
using BimContour.Revit.ElementArea.Models;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementArea.Services;

/// <summary>
///     Collects the cladding elements created in the model and computes the area of each one from
///     its geometry, or — when the user asked for the model selection — computes the area of exactly
///     the selected elements.
/// </summary>
/// <remarks>
///     The default set is the DirectShape elements of the «Стены» category whose «Комментарии»
///     parameter reads «Облицовка по грани»: each one is a thin plane repeating a source face, so the
///     cladding area of the element is the area of the front (wide) plane of the plate — the largest
///     planar face of every solid, summed over the solids, not the full surface of the body. The
///     result is in square meters. The calculation only reads the document; the write half (a separate
///     partial file) creates the project parameter and writes the values in named transactions, like
///     the ElementVolume module does for the volume. Everything runs on the Revit thread.
/// </remarks>
public sealed partial class CladdingAreaService
{
    private readonly ProjectParameterFileService _projectParameterFile;
    private readonly ILogger<CladdingAreaService> _logger;

    /// <summary>Creates the service.</summary>
    /// <param name="projectParameterFile">The module-owned temporary definition file for the project parameter.</param>
    /// <param name="logger">The module log.</param>
    public CladdingAreaService(ProjectParameterFileService projectParameterFile, ILogger<CladdingAreaService> logger)
    {
        _projectParameterFile = projectParameterFile;
        _logger = logger;
    }

    /// <summary>
    ///     Computes the area of the cladding elements (<paramref name="selection" /> is
    ///     <see langword="null" />) or of exactly the selected elements, and resolves the state of the
    ///     write parameter of every element.
    /// </summary>
    /// <param name="document">The document to read.</param>
    /// <param name="selection">
    ///     The element ids of the current model selection, or <see langword="null" /> to use the
    ///     default cladding filter. In the selection mode any element is counted, not just cladding.
    /// </param>
    /// <param name="settings">The run settings: the write parameter name and the creation flag.</param>
    /// <param name="progress">Optional progress sink for the progress window.</param>
    public AreaCalculation Calculate(
        Document document,
        IReadOnlyCollection<ElementId>? selection,
        AreaSettings settings,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var levels = LevelCatalog.Load(document);
        var elements = selection is null
            ? CollectCladdingElements(document)
            : ResolveSelectedElements(document, selection);
        var parameterName = settings.EffectiveParameterName;

        var rows = new List<AreaRow>(elements.Count);
        var elementsWithoutGeometry = 0;

        for (var index = 0; index < elements.Count; index++)
        {
            var element = elements[index];
            var area = ComputeAreaSquareMeters(element, out var hasGeometry);
            if (!hasGeometry) elementsWithoutGeometry++;

            var parameter = FindParameter(element, parameterName);
            var status = EvaluateStatus(
                parameter,
                area,
                settings.CreateProjectParameter,
                out var oldValue,
                out var parameterFound);

            rows.Add(new AreaRow(
                element.Id.ToLong(),
                levels.ResolveName(element),
                area,
                oldValue,
                parameterFound,
                status));

            var processed = index + 1;
            if (processed % ElementAreaConstants.ProgressStep == 0 || processed == elements.Count)
                Report(progress, ElementAreaText.ElementsProgressFormatText, processed, elements.Count);
        }

        rows.Sort((left, right) => left.ElementId.CompareTo(right.ElementId));
        var totalAreaSquareMeters = rows.Sum(row => row.AreaSquareMeters);

        _logger.LogInformation(
            "ElementArea: посчитано элементов: {Total}, без геометрии: {WithoutGeometry}, площадь: {Area} м², к записи: {ToWrite}.",
            rows.Count,
            elementsWithoutGeometry,
            totalAreaSquareMeters,
            rows.Count(row => row.NeedsWrite));

        return new AreaCalculation(rows, AreaFormat.Round(totalAreaSquareMeters), elementsWithoutGeometry, selection is not null);
    }

    /// <summary>
    ///     The default set: the DirectShape elements of the «Стены» category marked with the cladding
    ///     comment. The comment is read after the collector — the parameter value is a user string,
    ///     and the exact comparison keeps unrelated DirectShapes of the same category out.
    /// </summary>
    private static List<Element> CollectCladdingElements(Document document)
    {
        return document.CollectElements()
            .OfCategories(BuiltInCategory.OST_Walls)
            .OfClass<DirectShape>()
            .ToElements()
            .Where(IsCladdingElement)
            .ToList();
    }

    /// <summary>Whether the element carries the cladding marker in its «Комментарии» parameter.</summary>
    private static bool IsCladdingElement(Element element)
    {
        try
        {
            var comment = ReadComment(element);
            return !string.IsNullOrWhiteSpace(comment)
                   && string.Equals(comment!.Trim(), ElementAreaConstants.CladdingComment, StringComparison.Ordinal);
        }
        catch (Exception)
        {
            // Нечитаемый параметр — элемент не считается облицовочным.
            return false;
        }
    }

    /// <summary>
    ///     The element's «Комментарии» text: the built-in instance comments parameter, or — for a
    ///     DirectShape created by a third-party tool — a project parameter with the same local name.
    /// </summary>
    private static string? ReadComment(Element element)
    {
        var comment = element.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString();
        if (!string.IsNullOrWhiteSpace(comment)) return comment;

        return element.LookupParameter("Комментарии")?.AsString()
               ?? element.LookupParameter("Comments")?.AsString();
    }

    /// <summary>
    ///     Resolves the current selection to elements. Ids of deleted elements (the selection may be
    ///     stale) are left out; the caller reports an empty result.
    /// </summary>
    private static List<Element> ResolveSelectedElements(Document document, IReadOnlyCollection<ElementId> selection)
    {
        var elements = new List<Element>(selection.Count);
        foreach (var id in selection)
        {
            if (id is null || id == ElementId.InvalidElementId) continue;

            try
            {
                if (id.ToElementOrDefault<Element>(document) is { } element) elements.Add(element);
            }
            catch (Exception)
            {
                // Отрицательный/устаревший id из выделения — пропускаем.
            }
        }

        return elements;
    }

    /// <summary>
    ///     The cladding area of one element in square meters: the front (wide) plane of every solid is
    ///     summed, not the full surface of the plate. Nested geometry instances are followed through
    ///     their transformed instance geometry so a repeated body is not counted twice.
    /// </summary>
    private static double ComputeAreaSquareMeters(Element element, out bool hasGeometry)
    {
        hasGeometry = false;

        try
        {
            var options = new Options
            {
                ComputeReferences = false,
                IncludeNonVisibleObjects = false,
                DetailLevel = ViewDetailLevel.Fine
            };

            var geometry = element.get_Geometry(options);
            if (geometry is null) return 0.0;

            var areaSquareFeet = SumPanelAreas(geometry, 0, ref hasGeometry);
            if (areaSquareFeet <= 0.0) return 0.0;

            var areaSquareMeters = areaSquareFeet * ElementAreaConstants.SquareMetersPerSquareFoot;
            return AreaFormat.Round(areaSquareMeters);
        }
        catch (Exception)
        {
            // Элемент без читаемой геометрии оставляет нулевую площадь; он считается в сводке.
            return 0.0;
        }
    }

    /// <summary>Sums the cladding areas of the solids of one geometry element.</summary>
    private static double SumPanelAreas(GeometryElement geometry, int depth, ref bool hasGeometry)
    {
        if (depth > ElementAreaConstants.MaxGeometryDepth) return 0.0;

        var sum = 0.0;
        foreach (var geometryObject in geometry)
        {
            switch (geometryObject)
            {
                case Solid solid:
                    var panelArea = PanelAreaSquareFeet(solid);
                    if (panelArea > 0.0)
                    {
                        sum += panelArea;
                        hasGeometry = true;
                    }

                    break;

                case Mesh mesh:
                    var meshArea = MeshFrontAreaSquareFeet(mesh);
                    if (meshArea > 0.0)
                    {
                        sum += meshArea;
                        hasGeometry = true;
                    }

                    break;

                case GeometryInstance instance:
                    var instanceGeometry = instance.GetInstanceGeometry();
                    if (instanceGeometry is not null) sum += SumPanelAreas(instanceGeometry, depth + 1, ref hasGeometry);
                    break;

                case GeometryElement nested:
                    sum += SumPanelAreas(nested, depth + 1, ref hasGeometry);
                    break;
            }
        }

        return sum;
    }

    /// <summary>
    ///     The cladding area of one solid — the area of the panel's front (wide) plane, not the full
    ///     surface of the plate: the side faces, the back side and the 10 mm edge are not added.
    /// </summary>
    /// <remarks>
    ///     A flat panel is a thin plate, so its front plane is the largest planar face. A front plane
    ///     split into triangles by a mesh is the same plane under several faces: the coplanar faces
    ///     parallel to the largest one are summed on the larger of the two sides, which gives the
    ///     triangulated front. A body without a dominant planar face is a curved or mesh panel: its
    ///     front surface is the largest face, or — when the surface is split into many patches —
    ///     roughly half of the closed surface, the other half being the back side.
    /// </remarks>
    private static double PanelAreaSquareFeet(Solid solid)
    {
        try
        {
            if (solid.Faces.Size == 0) return 0.0;

            var faces = new List<FaceArea>();
            var totalArea = 0.0;
            var largestAnyArea = 0.0;
            PlanarFace? largestPlanar = null;
            var largestPlanarArea = 0.0;

            foreach (var face in solid.Faces.EnumerateValues())
            {
                double area;
                try
                {
                    area = face.Area;
                }
                catch (Exception)
                {
                    continue;
                }

                if (!IsUsable(area)) continue;

                totalArea += area;
                if (area > largestAnyArea) largestAnyArea = area;

                if (face is PlanarFace planar)
                {
                    if (area > largestPlanarArea)
                    {
                        largestPlanar = planar;
                        largestPlanarArea = area;
                    }

                    faces.Add(new FaceArea(area, planar.FaceNormal));
                }
                else
                {
                    faces.Add(new FaceArea(area, null));
                }
            }

            if (totalArea <= 0.0) return 0.0;

            if (largestPlanar is not null && largestPlanarArea >= totalArea * ElementAreaConstants.WideSideMinimumShare)
            {
                var normal = largestPlanar.FaceNormal;
                var sameSide = 0.0;
                var oppositeSide = 0.0;
                foreach (var face in faces)
                {
                    if (face.Normal is null) continue;

                    var dot = face.Normal.DotProduct(normal);
                    if (dot >= ElementAreaConstants.ParallelFacesCosine) sameSide += face.Area;
                    else if (dot <= -ElementAreaConstants.ParallelFacesCosine) oppositeSide += face.Area;
                }

                // Стороны пластины покрывают почти всю её поверхность — это лицевая и тыльная
                // плоскости; берём большую из них (у панели они равны, и это ровно площадь облицовки).
                if (sameSide + oppositeSide >= totalArea * ElementAreaConstants.ThinShellSideShare)
                    return Math.Max(sameSide, oppositeSide);

                return largestPlanarArea;
            }

            // Доминирующей плоской грани нет: криволинейная или mesh-панель. Одна большая грань —
            // лицевая поверхность целиком; много заплаток — лицевая сторона примерно равна половине
            // замкнутой поверхности, вторая половина — тыл.
            if (largestAnyArea >= totalArea * ElementAreaConstants.NonPlanarFrontMinimumShare) return largestAnyArea;

            return totalArea / 2.0;
        }
        catch (Exception)
        {
            return 0.0;
        }
    }

    /// <summary>Whether the face area is a positive finite number.</summary>
    private static bool IsUsable(double area) => area > 0.0 && !double.IsNaN(area) && !double.IsInfinity(area);

    /// <summary>
    ///     The cladding area of a triangulated (mesh) representation of a panel, in square feet: the
    ///     front surface is the sum of the triangle areas. An open mesh is the face sheet itself; a
    ///     closed mesh is a thin shell, so its triangle sum covers both sides and half of it is the
    ///     front plane (the thin edge is counted in the half as well and is negligible).
    /// </summary>
    private static double MeshFrontAreaSquareFeet(Mesh mesh)
    {
        try
        {
            var triangleCount = mesh.NumTriangles;
            if (triangleCount == 0) return 0.0;

            var totalArea = 0.0;
            for (var index = 0; index < triangleCount; index++)
            {
                var triangle = mesh.get_Triangle(index);
                totalArea += TriangleAreaSquareFeet(
                    triangle.get_Vertex(0),
                    triangle.get_Vertex(1),
                    triangle.get_Vertex(2));
            }

            if (!IsUsable(totalArea)) return 0.0;

            return mesh.IsClosed ? totalArea / 2.0 : totalArea;
        }
        catch (Exception)
        {
            return 0.0;
        }
    }

    /// <summary>The area of one triangle in square feet.</summary>
    private static double TriangleAreaSquareFeet(XYZ first, XYZ second, XYZ third)
    {
        var ab = second - first;
        var ac = third - first;
        return ab.CrossProduct(ac).GetLength() / 2.0;
    }

    /// <summary>One face of a solid: its area and its normal when the face is planar.</summary>
    private readonly struct FaceArea
    {
        public FaceArea(double area, XYZ? normal)
        {
            Area = area;
            Normal = normal;
        }

        public double Area { get; }

        public XYZ? Normal { get; }
    }

    /// <summary>
    ///     The write parameter of the element: the project parameter with the configured name (a shared
    ///     definition, so <see cref="Parameter.IsShared" />), not the built-in computed area parameter of
    ///     the category. A writable area parameter wins; a parameter of the right name but another type,
    ///     or a read-only one, is returned when no writable candidate exists — the row then reports the
    ///     reason. A read-only non-shared parameter is the built-in «Площадь» of the category and is not
    ///     the module's parameter, so it is skipped: the module then creates its own project parameter.
    /// </summary>
    private static Parameter? FindParameter(Element element, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(parameterName)) return null;

        try
        {
            Parameter? fallback = null;
            foreach (var parameter in element.GetParameters(parameterName))
            {
                if (parameter is null) continue;

                // Встроенная вычисляемая «Площадь» категории: read-only и не из общего определения.
                if (!parameter.IsShared && parameter.IsReadOnly) continue;

                if (!parameter.IsReadOnly && IsAreaParameter(parameter)) return parameter;
                fallback ??= parameter;
            }

            return fallback;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Whether the parameter holds an area: its definition's data type is <see cref="SpecTypeId.Area" />.</summary>
    private static bool IsAreaParameter(Parameter parameter)
    {
        try
        {
            var definition = parameter.Definition;
            return definition is not null && definition.GetDataType().Equals(SpecTypeId.Area);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The stored parameter value in square meters, or <see langword="null" /> when it is empty.</summary>
    private static double? ReadParameterArea(Parameter parameter)
    {
        try
        {
            if (parameter.StorageType != StorageType.Double || !parameter.HasValue) return null;

            return parameter.AsDouble().ToUnit(UnitTypeId.SquareMeters);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     The status of one calculated row: whether the area is known, whether the parameter can take
    ///     it and whether the current value already matches.
    /// </summary>
    private static AreaRowStatus EvaluateStatus(
        Parameter? parameter,
        double areaSquareMeters,
        bool createMissingParameter,
        out double? oldValueSquareMeters,
        out bool parameterFound)
    {
        oldValueSquareMeters = null;
        parameterFound = parameter is not null;

        if (areaSquareMeters <= 0.0) return AreaRowStatus.NoArea;
        if (parameter is null) return createMissingParameter ? AreaRowStatus.Calculated : AreaRowStatus.NoParameter;
        if (!IsAreaParameter(parameter)) return AreaRowStatus.WrongParameterType;
        if (parameter.IsReadOnly) return AreaRowStatus.ReadOnly;

        oldValueSquareMeters = ReadParameterArea(parameter);
        return AreaFormat.NeedsWrite(oldValueSquareMeters, areaSquareMeters)
            ? AreaRowStatus.Calculated
            : AreaRowStatus.Unchanged;
    }

    /// <summary>Reports the progress of one step, formatting the localized message for the window.</summary>
    private static void Report(Action<ProgressReport>? progress, string format, int processed, int total)
    {
        if (progress is null) return;

        var message = string.Format(CultureInfo.CurrentCulture, format, processed, total);
        progress(new ProgressReport(message, processed, total));
    }

    /// <summary>
    ///     The levels of the document and the rule that maps an element to one of them: the element's
    ///     own level association, or — for the cladding DirectShapes, which have none — the level its
    ///     geometry starts from.
    /// </summary>
    private sealed class LevelCatalog
    {
        private readonly Document _document;
        private readonly IReadOnlyList<Level> _levels;

        private LevelCatalog(Document document, IReadOnlyList<Level> levels)
        {
            _document = document;
            _levels = levels;
        }

        public static LevelCatalog Load(Document document)
        {
            var levels = document.CollectElements()
                .OfClass<Level>()
                .ToElements()
                .Cast<Level>()
                .OrderBy(level => level.ProjectElevation)
                .ToList();

            return new LevelCatalog(document, levels);
        }

        /// <summary>
        ///     The level name of the element: its own level association when Revit has one, otherwise
        ///     — a cladding DirectShape has none — the level the element's bottom sits on. The geometric
        ///     rule is the documented approximation: the highest level not above the bottom elevation
        ///     within the 30 cm tolerance, or the lowest level when the element is below all of them.
        /// </summary>
        public string ResolveName(Element element)
        {
            if (DeclaredLevel(element) is { } declared) return declared.Name;

            var bottomElevation = ReadBottomElevation(element);
            if (bottomElevation is null || _levels.Count == 0) return string.Empty;

            Level? best = null;
            foreach (var level in _levels)
            {
                if (level.ProjectElevation > bottomElevation.Value + ElementAreaConstants.LevelToleranceFeet) break;

                best = level;
            }

            return (best ?? _levels[0]).Name;
        }

        /// <summary>The level Revit associates with the element, or <see langword="null" /> when it has none.</summary>
        private Level? DeclaredLevel(Element element)
        {
            try
            {
                var levelId = element.LevelId;
                if (levelId is null || levelId == ElementId.InvalidElementId) return null;

                return levelId.ToElementOrDefault<Level>(_document);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>The bottom elevation of the element's model bounding box, in internal units.</summary>
        private static double? ReadBottomElevation(Element element)
        {
            try
            {
                return element.get_BoundingBox(null)?.Min.Z;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
