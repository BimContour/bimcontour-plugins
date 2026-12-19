using Autodesk.Revit.DB.Structure;
using BimContour.Revit.WallByFace.Core.Contours;
using BimContour.Revit.WallByFace.Core.Geometry;
using BimContour.Revit.WallByFace.Core.Results;
using BimContour.Revit.WallByFace.Models;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Reads the plan axes of the selected walls into the portable contour domain of
///     <c>BimContour.Revit.WallByFace.Core</c>: one <see cref="WallSegmentSource" /> per wall plus the
///     vertical constraints the created contour walls repeat. Everything the core cannot use becomes a
///     result row instead of an exception, so one unsuitable wall never fails the whole run.
/// </summary>
public sealed class WallContourReader
{
    /// <summary>The vertical deviation of a wall axis that still counts as horizontal: 0.1 mm.</summary>
    private const double HorizontalToleranceFeet = 0.1 / 304.8;

    /// <summary>The shortest wall the contour can be built of: 1 mm.</summary>
    private const double MinimumLengthFeet = 1.0 / 304.8;

    /// <summary>The smallest arc radius the contour can be built of: 1 mm.</summary>
    private const double MinimumRadiusFeet = 1.0 / 304.8;

    /// <summary>How close the read arc midpoint must be to the expected one to trust the direction: 0.01 mm.</summary>
    private const double ArcMidpointToleranceFeet = 0.01 / 304.8;

    /// <summary>
    ///     Reads the walls of the selected elements: the segments the closed contour is assembled from,
    ///     the rows of the elements that cannot take part in a contour, and the vertical data of every
    ///     wall that became a segment.
    /// </summary>
    /// <param name="document">The document the walls belong to; used to resolve the levels.</param>
    /// <param name="elements">The elements the filter selected.</param>
    public WallContourData Read(Document document, IReadOnlyList<Element> elements)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (elements is null) throw new ArgumentNullException(nameof(elements));

        var problemRows = new List<RunRow>();
        var verticalData = new Dictionary<long, WallVerticalData>();
        var segments = new List<WallSegmentSource>();

        foreach (var element in elements)
        {
            if (element is null) continue;

            var wallId = ElementIdCompat.ToLong(element.Id);
            if (element is not Wall wall || !IsWallCategory(wall))
            {
                problemRows.Add(CreateProblemRow(
                    wallId, string.Empty, BuildStatus.Skipped, "Не стена — пропущена."));
                continue;
            }

            if (!TryReadWall(document, wall, out var segment, out var vertical, out var problem))
            {
                problemRows.Add(problem!);
                continue;
            }

            segments.Add(segment!);
            verticalData[wallId] = vertical!;
        }

        // The created contour walls repeat the source walls' vertical constraints, so one contour cannot
        // mix levels: every wall of a mixed-level selection gets its own error row.
        if (segments.Count > 0 && verticalData.Values.Select(vertical => vertical.BaseLevelId).Distinct().Count() > 1)
        {
            foreach (var segment in segments)
            {
                problemRows.Add(CreateProblemRow(
                    segment.WallId,
                    SourceTypeNameOf(verticalData, segment.WallId),
                    BuildStatus.Error,
                    "Все стены контура должны быть на одном уровне."));
            }

            segments.Clear();
            verticalData.Clear();
        }

        return new WallContourData(segments, problemRows, verticalData);
    }

    /// <summary>
    ///     Reads one wall: the plan axis, the source thickness and the vertical data of the levels,
    ///     offsets and the structural flag. Unsupported walls return a problem row and no segment.
    /// </summary>
    private static bool TryReadWall(
        Document document,
        Wall wall,
        out WallSegmentSource? segment,
        out WallVerticalData? vertical,
        out RunRow? problemRow)
    {
        segment = null;
        vertical = null;
        problemRow = null;

        var wallId = ElementIdCompat.ToLong(wall.Id);
        var sourceTypeName = ReadSourceTypeName(wall);

        switch (wall.WallType.Kind)
        {
            case WallKind.Stacked:
                problemRow = CreateProblemRow(
                    wallId,
                    sourceTypeName,
                    BuildStatus.Skipped,
                    "Составная стена — пропущена: у её слоёв разные типы и толщины.");
                return false;
            case WallKind.Curtain:
                problemRow = CreateProblemRow(
                    wallId,
                    sourceTypeName,
                    BuildStatus.Skipped,
                    "Витражная стена — пропущена: контур строится из стеновых типов.");
                return false;
            case not WallKind.Basic:
                problemRow = CreateProblemRow(
                    wallId, sourceTypeName, BuildStatus.Skipped, "Стена неизвестного вида — пропущена.");
                return false;
        }

        // A stacked wall consists of member walls that are Wall elements of their own: the member axes
        // would duplicate the stacked wall axis and turn the contour into a branch.
        if (wall.IsStackedWallMember)
        {
            problemRow = CreateProblemRow(
                wallId,
                sourceTypeName,
                BuildStatus.Skipped,
                "Элемент составной стены — пропущен: контур строится по составной стене целиком.");
            return false;
        }

        if (!TryReadCurve(wall, sourceTypeName, out var planCurve, out var problem))
        {
            problemRow = problem;
            return false;
        }

        if (!TryReadVerticalData(document, wall, sourceTypeName, out vertical, out problem))
        {
            problemRow = problem;
            return false;
        }

        segment = new WallSegmentSource(wallId, planCurve!, ReadThicknessFeet(wall), vertical!.BaseLevelId);
        return true;
    }

    /// <summary>Reads the horizontal plan axis of the wall as a line or an arc.</summary>
    private static bool TryReadCurve(
        Wall wall,
        string sourceTypeName,
        out PlanCurve? planCurve,
        out RunRow? problemRow)
    {
        planCurve = null;
        problemRow = null;

        var wallId = ElementIdCompat.ToLong(wall.Id);
        if (wall.Location is not LocationCurve locationCurve || locationCurve.Curve is null)
        {
            problemRow = CreateProblemRow(
                wallId,
                sourceTypeName,
                BuildStatus.Error,
                "Неподдерживаемая геометрия оси стены — контур не построить.");
            return false;
        }

        var curve = locationCurve.Curve;
        switch (curve)
        {
            case Line line:
                {
                    var startPoint = line.GetEndPoint(0);
                    var endPoint = line.GetEndPoint(1);
                    if (Math.Abs(startPoint.Z - endPoint.Z) > HorizontalToleranceFeet)
                    {
                        problemRow = CreateProblemRow(
                            wallId,
                            sourceTypeName,
                            BuildStatus.Error,
                            "Ось стены не горизонтальна — контур строится в плане.");
                        return false;
                    }

                    if (line.Length < MinimumLengthFeet)
                    {
                        problemRow = CreateProblemRow(
                            wallId, sourceTypeName, BuildStatus.Skipped, "Слишком короткая стена — пропущена.");
                        return false;
                    }

                    planCurve = new PlanLine(
                        new PlanPoint(startPoint.X, startPoint.Y),
                        new PlanPoint(endPoint.X, endPoint.Y));
                    return true;
                }
            case Arc arc:
                {
                    if (!TryReadArc(arc, out var arcCurve, out var status, out var message))
                    {
                        problemRow = CreateProblemRow(wallId, sourceTypeName, status, message!);
                        return false;
                    }

                    planCurve = arcCurve;
                    return true;
                }
            default:
                problemRow = CreateProblemRow(
                    wallId,
                    sourceTypeName,
                    BuildStatus.Error,
                    "Неподдерживаемая геометрия оси стены — ось не прямая и не дуга.");
                return false;
        }
    }

    /// <summary>
    ///     Reads the horizontal arc of the wall axis. Revit stores an arc without a direction flag, so
    ///     the direction is recovered by comparing the arc midpoint with the midpoints predicted by the
    ///     clockwise and the counter-clockwise sweep; the plan geometry must match within 0.01 mm.
    /// </summary>
    private static bool TryReadArc(
        Arc arc,
        out PlanCurve? planCurve,
        out BuildStatus status,
        out string? message)
    {
        planCurve = null;
        status = BuildStatus.Error;
        message = null;

        var startPoint = arc.GetEndPoint(0);
        var endPoint = arc.GetEndPoint(1);
        var midPoint = arc.Evaluate(0.5, true);

        if (Math.Abs(startPoint.Z - endPoint.Z) > HorizontalToleranceFeet
            || Math.Abs(startPoint.Z - midPoint.Z) > HorizontalToleranceFeet)
        {
            message = "Ось стены не горизонтальна — контур строится в плане.";
            return false;
        }

        if (arc.Radius < MinimumRadiusFeet)
        {
            message = "Радиус оси стены меньше 1 мм — контур не построить.";
            return false;
        }

        if (arc.Length < MinimumLengthFeet)
        {
            status = BuildStatus.Skipped;
            message = "Слишком короткая стена — пропущена.";
            return false;
        }

        var center = new PlanPoint(arc.Center.X, arc.Center.Y);
        var start = new PlanPoint(startPoint.X, startPoint.Y);
        var mid = new PlanPoint(midPoint.X, midPoint.Y);
        if (!TryReadArcDirection(center, arc.Radius, arc.Length, start, mid, out var isCounterClockwise))
        {
            message = "Не удалось прочитать направление дуги оси стены — стена пропущена.";
            return false;
        }

        planCurve = new PlanArc(center, arc.Radius, start, new PlanPoint(endPoint.X, endPoint.Y), isCounterClockwise);
        return true;
    }

    /// <summary>
    ///     Tells whether the arc runs counter-clockwise in plan: the read midpoint is compared with the
    ///     two midpoints the arc sweep predicts in the clockwise and the counter-clockwise direction.
    /// </summary>
    private static bool TryReadArcDirection(
        PlanPoint center,
        double radius,
        double length,
        PlanPoint start,
        PlanPoint midpoint,
        out bool isCounterClockwise)
    {
        isCounterClockwise = false;
        if (radius <= 0 || length <= 0) return false;

        var sweep = length / radius;
        if (sweep <= 1e-9 || sweep >= 2 * Math.PI - 1e-9) return false;

        var startAngle = Math.Atan2(start.Y - center.Y, start.X - center.X);
        var counterClockwiseMidpoint = center + new PlanPoint(
            radius * Math.Cos(startAngle + sweep / 2),
            radius * Math.Sin(startAngle + sweep / 2));
        var clockwiseMidpoint = center + new PlanPoint(
            radius * Math.Cos(startAngle - sweep / 2),
            radius * Math.Sin(startAngle - sweep / 2));

        var counterClockwiseDistance = midpoint.DistanceTo(counterClockwiseMidpoint);
        var clockwiseDistance = midpoint.DistanceTo(clockwiseMidpoint);
        if (Math.Min(counterClockwiseDistance, clockwiseDistance) > ArcMidpointToleranceFeet) return false;

        isCounterClockwise = counterClockwiseDistance <= clockwiseDistance;
        return true;
    }

    /// <summary>Reads the vertical constraints the created contour walls repeat.</summary>
    private static bool TryReadVerticalData(
        Document document,
        Wall wall,
        string sourceTypeName,
        out WallVerticalData? vertical,
        out RunRow? problemRow)
    {
        vertical = null;
        problemRow = null;

        var wallId = ElementIdCompat.ToLong(wall.Id);
        var baseLevelId = ReadElementId(wall, BuiltInParameter.WALL_BASE_CONSTRAINT);
        if (!TryResolveLevel(document, baseLevelId, out var baseLevel))
        {
            problemRow = CreateProblemRow(
                wallId,
                sourceTypeName,
                BuildStatus.Error,
                "Не удалось определить базовый уровень стены — пропущена.");
            return false;
        }

        var topLevelId = ReadElementId(wall, BuiltInParameter.WALL_HEIGHT_TYPE);
        Level? topLevel = null;
        if (!TryResolveLevel(document, topLevelId, out topLevel))
        {
            // A top constraint that cannot be resolved is dropped: the created wall keeps the source
            // unconnected height instead of pointing at a level that no longer exists.
            topLevelId = 0;
        }

        vertical = new WallVerticalData(
            baseLevelId,
            baseLevel!.Name,
            sourceTypeName,
            ReadDouble(wall, BuiltInParameter.WALL_BASE_OFFSET),
            topLevelId,
            topLevel?.Name ?? string.Empty,
            ReadDouble(wall, BuiltInParameter.WALL_TOP_OFFSET),
            ReadDouble(wall, BuiltInParameter.WALL_USER_HEIGHT_PARAM),
            ReadStructural(wall));
        return true;
    }

    /// <summary>Resolves a stored level id; ids of missing levels and invalid ids fail.</summary>
    private static bool TryResolveLevel(Document document, long levelId, out Level? level)
    {
        level = null;
        if (!ElementIdCompat.TryCreate(levelId, out var elementId) || elementId is null) return false;

        level = elementId.ToElementOrDefault<Level>(document);
        return level is not null;
    }

    /// <summary>
    ///     The source wall thickness in feet: the wall width, the width of the wall type's compound
    ///     structure or — when neither is readable — zero. The flush mode offsets by half of it.
    /// </summary>
    private static double ReadThicknessFeet(Wall wall)
    {
        try
        {
            var width = wall.Width;
            if (width > 0) return width;
        }
        catch (Exception)
        {
            // A wall whose width is not readable falls back to its type.
        }

        try
        {
            return ContourCatalogService.ReadThicknessFeet(wall.WallType);
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>The name of the source wall type; empty when it cannot be read.</summary>
    private static string ReadSourceTypeName(Wall wall)
    {
        try
        {
            return wall.WallType.Name;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>Reads the structural usage of the wall: non-bearing walls are not structural.</summary>
    private static bool ReadStructural(Wall wall)
    {
        try
        {
            return wall.StructuralUsage != StructuralWallUsage.NonBearing;
        }
        catch (Exception)
        {
            // A wall whose structural usage is not readable falls back to the parameter.
        }

        try
        {
            var parameter = wall.FindParameter(BuiltInParameter.WALL_STRUCTURAL_SIGNIFICANT);
            return parameter is { StorageType: StorageType.Integer } && parameter.AsInteger() != 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static long ReadElementId(Element element, BuiltInParameter parameter)
    {
        try
        {
            var value = element.FindParameter(parameter);
            return value is { StorageType: StorageType.ElementId }
                ? ElementIdCompat.ToLong(value.AsElementId())
                : 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static double ReadDouble(Element element, BuiltInParameter parameter)
    {
        try
        {
            var value = element.FindParameter(parameter);
            return value is { StorageType: StorageType.Double } ? value.AsDouble() : 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static bool IsWallCategory(Wall wall)
    {
        try
        {
            return wall.Category is { } category
                   && ElementIdCompat.ToLong(category.Id) == (long)BuiltInCategory.OST_Walls;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string SourceTypeNameOf(IReadOnlyDictionary<long, WallVerticalData> verticalData, long wallId) =>
        verticalData.TryGetValue(wallId, out var vertical) ? vertical.SourceTypeName : string.Empty;

    private static RunRow CreateProblemRow(long wallId, string sourceTypeName, BuildStatus status, string message) =>
        new(wallId, sourceTypeName, 0, string.Empty, string.Empty, 0, status, message);
}

/// <summary>
///     The walls of one filter pass: the segments the core assembles a contour from, the rows of the
///     elements that cannot take part in it and the vertical data of every wall that became a segment,
///     keyed by the wall id.
/// </summary>
public sealed class WallContourData
{
    /// <summary>Creates the read result.</summary>
    /// <param name="segments">The plan segments of the walls usable for a contour.</param>
    /// <param name="problemRows">The rows of the elements skipped or rejected while reading.</param>
    /// <param name="verticalData">The vertical constraints of the walls that became segments.</param>
    public WallContourData(
        IReadOnlyList<WallSegmentSource> segments,
        IReadOnlyList<RunRow> problemRows,
        IReadOnlyDictionary<long, WallVerticalData> verticalData)
    {
        if (segments is null) throw new ArgumentNullException(nameof(segments));
        if (problemRows is null) throw new ArgumentNullException(nameof(problemRows));
        if (verticalData is null) throw new ArgumentNullException(nameof(verticalData));

        Segments = segments.ToArray();
        ProblemRows = problemRows.ToArray();
        VerticalData = verticalData.ToDictionary(pair => pair.Key, pair => pair.Value);
    }

    /// <summary>The plan segments of the walls usable for a contour.</summary>
    public IReadOnlyList<WallSegmentSource> Segments { get; }

    /// <summary>The rows of the elements skipped or rejected while reading.</summary>
    public IReadOnlyList<RunRow> ProblemRows { get; }

    /// <summary>The vertical constraints of the walls that became segments, keyed by the wall id.</summary>
    public IReadOnlyDictionary<long, WallVerticalData> VerticalData { get; }
}

/// <summary>
///     The vertical constraints of one source wall: the base level and offset, the top constraint (a
///     level or the unconnected height) and the structural flag. All lengths are Revit internal units
///     (feet).
/// </summary>
public sealed class WallVerticalData
{
    /// <summary>Creates the vertical data.</summary>
    /// <param name="baseLevelId">The base level element id.</param>
    /// <param name="baseLevelName">The base level name.</param>
    /// <param name="sourceTypeName">The name of the source wall type; empty when it cannot be read.</param>
    /// <param name="baseOffset">The base offset from the level in feet.</param>
    /// <param name="topLevelId">The top level element id; zero when the wall is not top-constrained.</param>
    /// <param name="topLevelName">The top level name; empty when the wall is not top-constrained.</param>
    /// <param name="topOffset">The top offset from the top level in feet.</param>
    /// <param name="unconnectedHeight">The unconnected height of the wall in feet.</param>
    /// <param name="structural">Whether the wall is structural.</param>
    public WallVerticalData(
        long baseLevelId,
        string baseLevelName,
        string sourceTypeName,
        double baseOffset,
        long topLevelId,
        string topLevelName,
        double topOffset,
        double unconnectedHeight,
        bool structural)
    {
        BaseLevelId = baseLevelId;
        BaseLevelName = baseLevelName;
        SourceTypeName = sourceTypeName;
        BaseOffset = baseOffset;
        TopLevelId = topLevelId;
        TopLevelName = topLevelName;
        TopOffset = topOffset;
        UnconnectedHeight = unconnectedHeight;
        Structural = structural;
    }

    /// <summary>The base level element id.</summary>
    public long BaseLevelId { get; }

    /// <summary>The base level name.</summary>
    public string BaseLevelName { get; }

    /// <summary>The name of the source wall type; empty when it cannot be read.</summary>
    public string SourceTypeName { get; }

    /// <summary>The base offset from the base level in feet.</summary>
    public double BaseOffset { get; }

    /// <summary>The top level element id; zero when the wall is not top-constrained.</summary>
    public long TopLevelId { get; }

    /// <summary>The top level name; empty when the wall is not top-constrained.</summary>
    public string TopLevelName { get; }

    /// <summary>The top offset from the top level in feet.</summary>
    public double TopOffset { get; }

    /// <summary>The unconnected height of the wall in feet.</summary>
    public double UnconnectedHeight { get; }

    /// <summary>Whether the wall is structural.</summary>
    public bool Structural { get; }
}
