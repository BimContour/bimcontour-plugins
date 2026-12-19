using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.WallByFace.Core.Results;
using BimContour.Revit.WallByFace.Core.Targets;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     The edge-wall engine: creates regular walls of the chosen wall type and level along the selected
///     edges of the source elements instead of their faces. A railing gives its path as the wall location
///     curve and its bounding box as the wall height and elevation; a roof or a floor gives the bottom
///     contour or the whole horizontal contour. This is how a thin wall type such as «Выступающий профиль»
///     becomes a continuous belt along a railing — the result is a normal Revit wall of the «Стены»
///     category, not a hosted sweep.
/// </summary>
/// <remarks>
///     Only a horizontal curve can become a wall location curve: a wall is vertical, so its location curve
///     lies in a horizontal plane. The height of the new wall and its offset from the chosen level come
///     from the vertical size and position of the source element, so the wall occupies the same belt as
///     the element. One wall is created per free horizontal curve; Revit joins the neighbours of a chain
///     at the shared endpoints. The walls are created inside the single run transaction and are marked
///     with the path signatures in Extensible Storage, so a repeated run skips the edges that already
///     carry a wall of the run.
/// </remarks>
public sealed class EdgeWallBuilder
{
    /// <summary>One metre in feet: the source geometry and the wall API are in feet.</summary>
    private const double FeetToMeters = 0.3048;

    /// <summary>
    ///     The smallest wall height Revit can build, in feet (33 mm). A wall whose height is below the
    ///     Revit minimum does not fail at <c>Wall.Create</c> — it fails at the commit with the unresolvable
    ///     error «Не удалось сформировать стену» and rolls the whole run back. The threshold was measured
    ///     in Revit 2022: 30 mm walls roll back, 32 mm and higher commit, for any wall thickness between
    ///     5 and 50 mm. Elements thinner than this (a roof modelled as a 10–30 mm surface) are reported as
    ///     skipped instead of breaking the run.
    /// </summary>
    private const double MinimumWallHeightFeet = 33.0 / 304.8;

    /// <summary>One millimetre in feet.</summary>
    private const double MillimetreToFeet = 1.0 / 304.8;

    private readonly ProgressWindowService _progress;
    private readonly ILogger<EdgeWallBuilder> _logger;

    /// <summary>Creates the edge-wall engine.</summary>
    /// <param name="progress">The progress window shown while the walls are built.</param>
    /// <param name="logger">The plugin log.</param>
    public EdgeWallBuilder(ProgressWindowService progress, ILogger<EdgeWallBuilder> logger)
    {
        _progress = progress;
        _logger = logger;
    }

    /// <summary>
    ///     Builds the walls along the edges of the collected elements and returns the result rows. The
    ///     rows already carry the element metadata; this method sets the statuses, the wall ids, the belt
    ///     length and the messages. Must be called on the Revit thread inside the run transaction.
    /// </summary>
    /// <param name="document">The document to build in.</param>
    /// <param name="sources">The collected elements.</param>
    /// <param name="rows">The result rows, one per collected element, in the filter order.</param>
    /// <param name="wallType">The base wall type the section type is derived from (material and layers).</param>
    /// <param name="level">The level the walls are based on and the offset is measured from.</param>
    /// <param name="rule">The edge rule: bottom edges or the whole contour.</param>
    /// <param name="thicknessMm">The wall thickness in millimetres — the section width of the created walls.</param>
    internal IReadOnlyList<BuildRow> Build(
        Document document,
        IReadOnlyList<SourceElementInfo> sources,
        IReadOnlyList<BuildRow> rows,
        WallType wallType,
        Level level,
        EdgeRule rule,
        double thicknessMm)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        if (rows is null) throw new ArgumentNullException(nameof(rows));
        if (wallType is null) throw new ArgumentNullException(nameof(wallType));
        if (level is null) throw new ArgumentNullException(nameof(level));
        if (rule is null) throw new ArgumentNullException(nameof(rule));

        // The created walls carry the section the user asked for, not the thickness of the base type: the
        // engine creates (or reuses) the «Выступающие профили» wall type with the requested width.
        var profileWallType = ResolveProfileWallType(document, wallType, thicknessMm);

        var occupied = ProfileHostMarks.ReadOccupiedSignatures(document, TargetKind.Walls);
        var processed = 0;
        foreach (var source in sources)
        {
            processed++;
            _progress.Report(
                "Элемент " + processed + " из " + sources.Count + ": " + source.Name,
                processed,
                sources.Count);

            var row = rows.FirstOrDefault(candidate => candidate.ElementId == source.ElementId);
            if (row is null || row.Status == BuildStatus.Skipped) continue;

            try
            {
                BuildElement(document, source.Element, row, profileWallType, level, rule, occupied);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "WallByFace: edge walls of element {ElementId} were not built.", source.ElementId);
                row.Status = BuildStatus.Error;
                row.Message = exception.Message;
            }
        }

        return rows;
    }

    /// <summary>Builds the walls along the free edges of one element and fills its result row.</summary>
    private void BuildElement(
        Document document,
        Element element,
        BuildRow row,
        WallType wallType,
        Level level,
        EdgeRule rule,
        HashSet<string> occupied)
    {
        var shape = ReadElementShape(document, element, level);
        if (shape.Curves.Count == 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = "Нет кромок у элемента";
            return;
        }

        if (shape.HeightFeet < MinimumWallHeightFeet)
        {
            var heightMm = shape.HeightFeet * FeetToMeters * 1000;
            row.Status = BuildStatus.Skipped;
            row.Message = "Высота элемента "
                          + heightMm.ToString("0.#", CultureInfo.InvariantCulture)
                          + " мм меньше минимальной высоты стены Revit (33 мм)";
            return;
        }

        var toleranceFeet = rule.ToleranceMeters / FeetToMeters;
        var candidates = new List<EdgeCandidate>(shape.Curves.Count);
        var signatures = new List<string>(shape.Curves.Count);
        foreach (var curve in shape.Curves)
        {
            candidates.Add(ToCandidate(curve));
            signatures.Add(HelperProfileHosts.SignatureOf(curve));
        }

        var minimumZMeters = shape.RuleMinimumZFeet * FeetToMeters;
        var selected = new List<int>(candidates.Count);
        for (var index = 0; index < candidates.Count; index++)
        {
            if (EdgeSelector.IsSelected(candidates[index], rule, minimumZMeters)) selected.Add(index);
        }

        if (selected.Count == 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = rule.Mode == EdgeMode.Bottom
                ? "Нет нижних кромок у элемента"
                : "Нет кромок, подходящих под правило";
            return;
        }

        var free = new List<int>(selected.Count);
        foreach (var index in selected)
        {
            if (!occupied.Contains(signatures[index])) free.Add(index);
        }

        if (free.Count == 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = "Все подходящие кромки уже заняты стенами ("
                          + selected.Count.ToString(CultureInfo.InvariantCulture) + ")";
            return;
        }

        var wallIds = new List<long>();
        var lengthMeters = 0.0;
        var covered = 0;
        string? firstError = null;

        foreach (var index in free)
        {
            var curve = shape.Curves[index];

            var locationCurves = new List<Curve>(2);
            string? skipReason = null;

            if (IsClosedCurve(curve, toleranceFeet))
            {
                // A closed edge (a real full circle — Revit's Curve.IsCyclic is true for every arc, so the
                // endpoint distance tells the closed one apart) cannot be the location curve of one wall:
                // Revit rejects it with "The curve argument is not valid for wall creation". Split the
                // circle into two half arcs and create two walls that together repeat the original edge.
                if (curve is Arc circle && circle.Radius > toleranceFeet)
                {
                    locationCurves.AddRange(SplitFullCircle(circle));
                }
                else
                {
                    skipReason = "Замкнутая кромка не может быть трассой стены";
                }
            }
            else if (!IsHorizontal(curve, toleranceFeet))
            {
                skipReason = "Кромка не лежит в горизонтальной плоскости";
            }
            else
            {
                locationCurves.Add(curve);
            }

            if (skipReason is not null)
            {
                firstError ??= skipReason;
                _logger.LogWarning(
                    "WallByFace: кромка элемента {ElementId} пропущена ({Reason}): {CurveType}, длина {LengthFeet} ft, {Start} -> {End}.",
                    row.ElementId,
                    skipReason,
                    curve.GetType().Name,
                    curve.Length,
                    curve.GetEndPoint(0),
                    curve.GetEndPoint(1));
                continue;
            }

            var createdAny = false;
            foreach (var locationCurve in locationCurves)
            {
                try
                {
                    // The location curve of a wall lies in a horizontal plane at the wall base: lift the
                    // element edge to its bottom elevation, the vertical position is set by the level offset.
                    var placed = PlaceCurveAtElevation(locationCurve, shape.MinimumZFeet);
                    var wall = Wall.Create(
                        document,
                        placed,
                        wallType.Id,
                        level.Id,
                        shape.HeightFeet,
                        shape.OffsetFeet,
                        false,
                        false);
                    if (wall is null) continue;

                    wallIds.Add(ElementIdCompat.ToLong(wall.Id));
                    createdAny = true;
                    ProfileHostMarks.Mark(wall, new[] { signatures[index] });
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException exception)
                {
                    firstError ??= Describe(exception);
                    _logger.LogWarning(
                        exception,
                        "WallByFace: кромка {CurveType} элемента {ElementId} длиной {LengthFeet} ft ({Start} -> {End}) не стала стеной.",
                        locationCurve.GetType().Name,
                        row.ElementId,
                        locationCurve.Length,
                        locationCurve.GetEndPoint(0),
                        locationCurve.GetEndPoint(1));
                }
            }

            if (!createdAny) continue;

            lengthMeters += candidates[index].LengthMeters;
            covered++;
            occupied.Add(signatures[index]);
        }

        row.CreatedIds.AddRange(wallIds);
        row.LengthMeters = Math.Round(lengthMeters, 4);

        if (wallIds.Count == 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = firstError is { Length: > 0 }
                ? firstError
                : "Кромки не стали стенами";
            return;
        }

        row.Status = BuildStatus.Built;
        if (covered < free.Count)
        {
            row.Message = firstError is { Length: > 0 }
                ? "Не все кромки стали стенами: " + firstError
                : "Не все кромки стали стенами";
        }
    }

    /// <summary>The world geometry of one element the edge walls are built from.</summary>
    private readonly struct ElementShape
    {
        public ElementShape(
            IReadOnlyList<Curve> curves,
            double minimumZFeet,
            double ruleMinimumZFeet,
            double heightFeet,
            double offsetFeet)
        {
            Curves = curves;
            MinimumZFeet = minimumZFeet;
            RuleMinimumZFeet = ruleMinimumZFeet;
            HeightFeet = heightFeet;
            OffsetFeet = offsetFeet;
        }

        /// <summary>The horizontal and sloped curves of the element, in world coordinates.</summary>
        public IReadOnlyList<Curve> Curves { get; }

        /// <summary>The lowest elevation of the element, in feet — the base of the new walls.</summary>
        public double MinimumZFeet { get; }

        /// <summary>
        ///     The elevation the bottom edge rule compares to, in feet: the lowest elevation of the element, or
        ///     the lowest point of a railing path — the path of a railing floats above the modelled lamella, so
        ///     its own elevation is the bottom of the path, not the bottom of the element box.
        /// </summary>
        public double RuleMinimumZFeet { get; }

        /// <summary>The vertical size of the element, in feet — the height of the new walls.</summary>
        public double HeightFeet { get; }

        /// <summary>The offset of the element bottom from the chosen level, in feet.</summary>
        public double OffsetFeet { get; }
    }

    /// <summary>
    ///     Reads the curves of the element: the path of a railing, or the edges of the element solids.
    ///     The vertical size and the bottom elevation come from the element bounding box; a railing's
    ///     bounding box needs a view, so the active view is passed when the plain one is unavailable.
    /// </summary>
    private static ElementShape ReadElementShape(Document document, Element element, Level level)
    {
        IReadOnlyList<Curve> curves;
        if (element is Railing railing)
        {
            var path = railing.GetPath();
            curves = path is null ? Array.Empty<Curve>() : path.Where(curve => curve is not null).ToList();
        }
        else
        {
            var curvesBySignature = new Dictionary<string, Curve>(StringComparer.Ordinal);
            foreach (var solid in SolidReader.ReadElementSolids(element))
            {
                foreach (Edge edge in solid.Edges)
                {
                    Curve curve;
                    try
                    {
                        curve = edge.AsCurve();
                    }
                    catch (Autodesk.Revit.Exceptions.ApplicationException)
                    {
                        continue;
                    }

                    if (curve is null || !curve.IsBound) continue;

                    var signature = HelperProfileHosts.SignatureOf(curve);
                    if (!curvesBySignature.ContainsKey(signature)) curvesBySignature.Add(signature, curve);
                }
            }

            curves = curvesBySignature.Values.ToList();
        }

        var bounds = ReadBounds(document, element);
        double curveMinimumZ = double.MaxValue;
        double curveMaximumZ = double.MinValue;
        foreach (var curve in curves)
        {
            foreach (var point in curve.Tessellate())
            {
                curveMinimumZ = Math.Min(curveMinimumZ, point.Z);
                curveMaximumZ = Math.Max(curveMaximumZ, point.Z);
            }
        }

        // The wall base and the rule reference differ for a railing: the modelled lamella sits below the
        // path, so the element box gives the base and the height, while the bottom edge rule must compare
        // the path curves with the path elevation itself.
        var bottomZ = curveMinimumZ;
        var maximumZ = curveMaximumZ;
        if (bounds is not null)
        {
            bottomZ = Math.Min(bottomZ, bounds.Min.Z);
            maximumZ = Math.Max(maximumZ, bounds.Max.Z);
        }

        if (bottomZ > maximumZ || double.IsInfinity(bottomZ)) return new ElementShape(curves, 0, 0, 0, 0);

        var ruleMinimumZ = element is Railing ? curveMinimumZ : bottomZ;
        return new ElementShape(
            curves,
            bottomZ,
            ruleMinimumZ,
            maximumZ - bottomZ,
            // The wall base offset is measured from the level's project elevation, not from
            // Level.Elevation (relative to the project base point).
            bottomZ - level.ProjectElevation);
    }

    private static BoundingBoxXYZ? ReadBounds(Document document, Element element)
    {
        try
        {
            return element.get_BoundingBox(null) ?? element.get_BoundingBox(document.ActiveView);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Resolves the wall type of the created walls: «Выступающие профили» with the requested thickness.
    ///     An existing type with the same name and width is reused, so a repeated run does not grow the type
    ///     list; otherwise the base type is duplicated, reduced to a single layer of the requested width and
    ///     named after the target section. The type keeps the material of the base type.
    /// </summary>
    private static WallType ResolveProfileWallType(Document document, WallType baseType, double thicknessMm)
    {
        // The document type «Выступающий профиль» wins when it already exists: the project's own type
        // carries the section and material the user wants, and the thickness field is only the fallback
        // for a document that has no such type yet.
        var existing = FindWallTypeByName(document, WallByFaceConstants.EdgeWallTypeName);
        if (existing is not null) return existing;

        var thicknessFeet = Math.Max(thicknessMm, 1.0) * MillimetreToFeet;
        var name = MakeUniqueWallTypeName(document, WallByFaceConstants.EdgeWallTypeName);

        var wallType = (WallType)baseType.Duplicate(name);
        var structure = wallType.GetCompoundStructure();
        if (structure is not null)
        {
            var layers = structure.GetLayers();
            var function = layers.Count > 0 ? layers[0].Function : MaterialFunctionAssignment.Structure;
            var materialId = layers.Count > 0 ? layers[0].MaterialId : ElementId.InvalidElementId;
            structure.SetLayers(new List<CompoundStructureLayer>
            {
                new CompoundStructureLayer(thicknessFeet, function, materialId)
            });
            wallType.SetCompoundStructure(structure);
        }

        return wallType;
    }

    private static WallType? FindWallTypeByName(Document document, string name) =>
        new FilteredElementCollector(document)
            .OfClass(typeof(WallType))
            .ToElements()
            .Cast<WallType>()
            .FirstOrDefault(type => type.Kind == WallKind.Basic
                                    && string.Equals(type.Name, name, StringComparison.OrdinalIgnoreCase));

    private static string MakeUniqueWallTypeName(Document document, string name)
    {
        if (FindWallTypeByName(document, name) is null) return name;

        for (var index = 2; index < 1000; index++)
        {
            var candidate = name + " (" + index.ToString(CultureInfo.InvariantCulture) + ")";
            if (FindWallTypeByName(document, candidate) is null) return candidate;
        }

        return name + " (" + Guid.NewGuid().ToString("N").Substring(0, 6) + ")";
    }

    /// <summary>
    ///     Moves the curve to the given elevation, keeping its shape: the wall location curve is horizontal
    ///     and is placed at the wall base elevation.
    /// </summary>
    private static Curve PlaceCurveAtElevation(Curve curve, double elevationFeet)
    {
        var shift = elevationFeet - curve.GetEndPoint(0).Z;
        if (Math.Abs(shift) < 1e-9) return curve;

        return curve.CreateTransformed(Transform.CreateTranslation(new XYZ(0, 0, shift)));
    }

    /// <summary>
    ///     Tells whether the curve is closed — a full circle rather than an arc with two distinct ends.
    ///     <see cref="Curve.IsCyclic" /> cannot answer this: Revit reports it as true for every arc, open or
    ///     closed, so only the distance between the endpoints is meaningful.
    /// </summary>
    private static bool IsClosedCurve(Curve curve, double toleranceFeet) =>
        curve.IsBound
        && curve.GetEndPoint(0).DistanceTo(curve.GetEndPoint(1)) <= toleranceFeet;

    /// <summary>
    ///     Splits a full circle into two half arcs that can be used as wall location curves. The plane frame
    ///     of the original arc is reused, so the two halves follow exactly the same circle.
    /// </summary>
    private static IReadOnlyList<Curve> SplitFullCircle(Arc circle)
    {
        var xAxis = circle.XDirection;
        if (xAxis.GetLength() < 1e-9)
            xAxis = (circle.GetEndPoint(0) - circle.Center).Normalize();

        var yAxis = circle.YDirection;
        if (yAxis.GetLength() < 1e-9) yAxis = circle.Normal.CrossProduct(xAxis);

        return new List<Curve>(2)
        {
            Arc.Create(circle.Center, circle.Radius, 0, Math.PI, xAxis, yAxis),
            Arc.Create(circle.Center, circle.Radius, Math.PI, 2 * Math.PI, xAxis, yAxis)
        };
    }

    /// <summary>
    ///     Tells whether the whole curve lies in a horizontal plane (in feet). A wall location curve is
    ///     horizontal; checking only the endpoints is not enough, because an arc in a vertical plane has
    ///     both endpoints at the same elevation while its middle leaves the plane — Revit rejects such a
    ///     curve with «The curve argument is not valid for wall creation».
    /// </summary>
    private static bool IsHorizontal(Curve curve, double toleranceFeet)
    {
        var points = curve.Tessellate();
        if (points.Count == 0) return false;

        var firstZ = points[0].Z;
        foreach (var point in points)
        {
            if (Math.Abs(point.Z - firstZ) > toleranceFeet) return false;
        }

        return true;
    }

    /// <summary>Snapshots the curve for the core edge rule: the length and the endpoints in metres.</summary>
    private static EdgeCandidate ToCandidate(Curve curve)
    {
        var start = curve.GetEndPoint(0);
        var end = curve.GetEndPoint(1);

        return new EdgeCandidate(
            curve.Length * FeetToMeters,
            start.X * FeetToMeters,
            start.Y * FeetToMeters,
            start.Z * FeetToMeters,
            end.X * FeetToMeters,
            end.Y * FeetToMeters,
            end.Z * FeetToMeters);
    }

    /// <summary>
    ///     Describes a Revit exception for a result row: Revit often rejects a wall path with an
    ///     application exception whose message is empty, so the exception type is used then.
    /// </summary>
    private static string Describe(Autodesk.Revit.Exceptions.ApplicationException exception) =>
        string.IsNullOrWhiteSpace(exception.Message) ? exception.GetType().Name : exception.Message;
}
