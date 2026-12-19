using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.WallByFace.Core.Contours;
using BimContour.Revit.WallByFace.Core.Geometry;
using BimContour.Revit.WallByFace.Core.Offsetting;
using BimContour.Revit.WallByFace.Core.Results;
using BimContour.Revit.WallByFace.Models;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Runs the «Контур стен» tab: <see cref="Scan" /> collects the walls, assembles their closed
///     contours and offsets them without touching the model; <see cref="Build" /> repeats the same plan
///     and creates the offset contour walls in one transaction. Every wall that cannot take part becomes
///     a result row, so one unsuitable wall never fails the run.
/// </summary>
public sealed class ContourBuildService
{
    private const string TransactionName = "Контур стен: построение смещённого контура";

    /// <summary>The smallest height the contour wall is created with: a smaller value means «unknown».</summary>
    private const double MinimumHeightFeet = 0.01;

    /// <summary>The wall height used when neither the unconnected height nor the top level is readable.</summary>
    private const double FallbackHeightFeet = 1.0;

    private readonly ContourElementFilterCollector _collector;
    private readonly WallContourReader _reader;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<ContourBuildService> _logger;

    /// <summary>Creates the service with its filter, wall reader and progress dependencies.</summary>
    /// <param name="collector">The element filter that selects the source walls.</param>
    /// <param name="reader">The reader of the walls' plan axes and vertical constraints.</param>
    /// <param name="progress">The shared progress window service the UI opens.</param>
    /// <param name="logger">The plugin log.</param>
    public ContourBuildService(
        ContourElementFilterCollector collector,
        WallContourReader reader,
        ProgressWindowService progress,
        ILogger<ContourBuildService> logger)
    {
        _collector = collector ?? throw new ArgumentNullException(nameof(collector));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _progress = progress ?? throw new ArgumentNullException(nameof(progress));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Checks the selection without changing the model: reads the source walls, assembles the closed
    ///     contours, offsets them and returns the rows of the walls found and of the problems.
    /// </summary>
    /// <param name="application">The Revit UI application the active document is taken from.</param>
    /// <param name="request">The filter, the element source and the offset parameters of the run.</param>
    /// <returns>The result rows and the number of closed contours found.</returns>
    /// <exception cref="InvalidOperationException">There is no active document or no valid wall type.</exception>
    public RunSnapshot Scan(UIApplication application, RunRequest request)
    {
        var document = GetDocument(application);
        var plan = Plan(document, request);

        return CreateSnapshot(document, plan.Rows, plan.LoopCount, 0, Array.Empty<long>());
    }

    /// <summary>
    ///     Builds the offset contour: repeats the scan plan and creates the offset walls in one
    ///     transaction. A wall Revit refuses to create becomes an error row and the run continues; a
    ///     rolled back commit turns every created row into an error row, so the table never promises a
    ///     wall that did not reach the model.
    /// </summary>
    /// <param name="application">The Revit UI application the active document is taken from.</param>
    /// <param name="request">The filter, the element source and the offset parameters of the run.</param>
    /// <returns>The result rows and the ids of the created walls.</returns>
    /// <exception cref="InvalidOperationException">
    ///     There is no active document, the document is read-only or no valid wall type is found.
    /// </exception>
    public RunSnapshot Build(UIApplication application, RunRequest request)
    {
        var document = GetDocument(application);
        if (document.IsReadOnly)
        {
            throw new InvalidOperationException("Документ открыт только для чтения — построить контур стен нельзя.");
        }

        var plan = Plan(document, request);
        var created = new List<CreatedWall>();
        if (plan.Planned.Count > 0)
        {
            using var transaction = ContourBuildTransaction.Start(document, TransactionName, _logger);

            for (var index = 0; index < plan.Planned.Count; index++)
            {
                var planned = plan.Planned[index];
                _progress.Report("Создание стен контура…", index, plan.Planned.Count);

                try
                {
                    var wall = CreateWall(
                        document, planned.Segment, plan.WallType, plan.BaseLevel!, plan.WallData, out var note);
                    created.Add(new CreatedWall(planned.RowIndex, wall.Id, note));
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(
                        exception,
                        "WallContour: не удалось создать стену по исходной стене {SourceWallId}.",
                        planned.Segment.Source.Source.WallId);
                    plan.Rows[planned.RowIndex] = ReplaceRow(
                        plan.Rows[planned.RowIndex],
                        BuildStatus.Error,
                        string.Concat("Не удалось создать стену: ", exception.Message));
                }
            }

            _progress.Report("Фиксация изменений…", plan.Planned.Count, plan.Planned.Count);
            var committed = transaction.Commit();
            if (committed)
            {
                ApplyCommittedRows(document, plan, created);
            }
            else
            {
                var reason = transaction.Messages.Count == 0
                    ? "Revit откатил транзакцию построения контура."
                    : string.Concat(
                        "Revit откатил транзакцию построения контура: ",
                        string.Join("; ", transaction.Messages));
                foreach (var createdWall in created)
                {
                    plan.Rows[createdWall.RowIndex] = ReplaceRow(plan.Rows[createdWall.RowIndex], BuildStatus.Error, reason);
                }
            }
        }

        var createdWallIds = new List<long>();
        foreach (var row in plan.Rows)
        {
            if (row.CreatedWallId > 0) createdWallIds.Add(row.CreatedWallId);
        }

        return CreateSnapshot(document, plan.Rows, plan.LoopCount, createdWallIds.Count, createdWallIds);
    }

    /// <summary>
    ///     Turns the rows of the walls a committed transaction created into <c>Built</c> rows. A wall
    ///     Revit removed while resolving the commit failures does not count as built.
    /// </summary>
    private void ApplyCommittedRows(Document document, BuildPlan plan, IReadOnlyList<CreatedWall> created)
    {
        foreach (var createdWall in created)
        {
            var row = plan.Rows[createdWall.RowIndex];
            if (document.GetElement(createdWall.Id) is null)
            {
                _logger.LogWarning(
                    "WallContour: Revit удалил созданную стену {WallId} при фиксации транзакции.",
                    ElementIdCompat.ToLong(createdWall.Id));
                plan.Rows[createdWall.RowIndex] = ReplaceRow(
                    row, BuildStatus.Error, "Revit удалил созданную стену при фиксации транзакции.");
                continue;
            }

            plan.Rows[createdWall.RowIndex] = new RunRow(
                row.SourceWallId,
                row.SourceTypeName,
                ElementIdCompat.ToLong(createdWall.Id),
                row.WallTypeName,
                row.LevelName,
                row.LengthMeters,
                BuildStatus.Built,
                createdWall.Note ?? string.Empty);
        }
    }

    /// <summary>
    ///     The shared part of a scan and a build: filter the elements, read the walls, assemble and
    ///     offset the closed contours and compose the rows. Never changes the model.
    /// </summary>
    private BuildPlan Plan(Document document, RunRequest request)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (request.Filter is null) throw new InvalidOperationException("Фильтр отбора стен не задан.");

        var wallType = ResolveWallType(document, request.WallTypeId);
        var wallData = _reader.Read(document, _collector.Collect(document, request.Filter, request.Scope));

        var rows = new List<RunRow>(wallData.ProblemRows);
        var planned = new List<PlannedSegment>();
        var analysis = ContourChainBuilder.Build(
            wallData.Segments,
            WallByFaceConstants.ContourEndpointToleranceMillimeters / 304.8);

        var representedWallIds = new HashSet<long>(rows.Where(row => row.SourceWallId > 0).Select(row => row.SourceWallId));
        var contourWallIds = new HashSet<long>();
        foreach (var loop in analysis.ClosedLoops)
        {
            foreach (var segment in loop.Segments) contourWallIds.Add(segment.Source.WallId);
        }

        // An open chain is not a contour: each of its walls gets an error row explaining the break.
        var openChainWallIds = new HashSet<long>();
        foreach (var chain in analysis.OpenChains)
        {
            foreach (var segment in chain.Segments) openChainWallIds.Add(segment.Source.WallId);
        }

        foreach (var wallId in openChainWallIds)
        {
            if (!representedWallIds.Add(wallId)) continue;
            rows.Add(CreateErrorRow(wallId, SourceTypeNameOf(wallData, wallId), ContourText.Issue(ContourIssueKind.OpenChain)));
        }

        // The builder reports the more specific reasons (a branch node, a duplicate wall, a contour of
        // too few walls) for its own walls: the wall gets the issue text when no row carries it yet.
        foreach (var issue in analysis.Issues)
        {
            if (issue.WallId is not long wallId) continue;
            if (!representedWallIds.Add(wallId)) continue;
            rows.Add(CreateErrorRow(wallId, SourceTypeNameOf(wallData, wallId), issue.Message));
        }

        // Walls that joined neither a closed loop nor an open chain sit at a branch or a duplicate node.
        foreach (var segment in wallData.Segments)
        {
            var wallId = segment.WallId;
            if (contourWallIds.Contains(wallId) || openChainWallIds.Contains(wallId)) continue;
            if (!representedWallIds.Add(wallId)) continue;
            rows.Add(CreateErrorRow(wallId, SourceTypeNameOf(wallData, wallId), ContourText.Issue(ContourIssueKind.Branch)));
        }

        var offsetRequest = new OffsetRequest(
            request.Direction,
            request.Mode,
            request.DistanceMillimeters.FromMillimeters(),
            ContourCatalogService.ReadThicknessFeet(wallType));

        foreach (var loop in analysis.ClosedLoops)
        {
            var offsetResult = LoopOffsetEngine.Offset(loop, offsetRequest);
            if (!offsetResult.IsSuccess || offsetResult.Loop is null)
            {
                var message = string.IsNullOrWhiteSpace(offsetResult.FailureMessage)
                    ? "Не удалось сместить контур — проверьте выбранное направление и расстояние."
                    : offsetResult.FailureMessage!;
                foreach (var segment in loop.Segments)
                {
                    var wallId = segment.Source.WallId;
                    if (!representedWallIds.Add(wallId)) continue;
                    rows.Add(CreateErrorRow(wallId, SourceTypeNameOf(wallData, wallId), message));
                }

                continue;
            }

            foreach (var segment in offsetResult.Loop.Segments)
            {
                var source = segment.Source.Source;
                rows.Add(new RunRow(
                    source.WallId,
                    SourceTypeNameOf(wallData, source.WallId),
                    0,
                    wallType.Name,
                    LevelNameOf(wallData, source.WallId),
                    segment.Curve.Length.ToMeters(),
                    BuildStatus.Found,
                    string.Empty));
                planned.Add(new PlannedSegment(rows.Count - 1, segment));
            }
        }

        var baseLevel = planned.Count == 0 ? null : ResolveBaseLevel(document, wallData);
        if (planned.Count > 0 && baseLevel is null)
        {
            foreach (var plannedSegment in planned)
            {
                rows[plannedSegment.RowIndex] = ReplaceRow(
                    rows[plannedSegment.RowIndex],
                    BuildStatus.Error,
                    "Не удалось определить базовый уровень стен контура.");
            }

            planned.Clear();
        }

        return new BuildPlan(wallType, baseLevel, rows, planned, analysis.ClosedLoops.Count, wallData);
    }

    /// <summary>Creates one wall of the offset contour and transfers the source vertical constraints.</summary>
    private static Wall CreateWall(
        Document document,
        OffsetSegment segment,
        WallType wallType,
        Level baseLevel,
        WallContourData wallData,
        out string? note)
    {
        var sourceWallId = segment.Source.Source.WallId;
        if (!wallData.VerticalData.TryGetValue(sourceWallId, out var vertical))
        {
            throw new InvalidOperationException("не найдены вертикальные ограничения исходной стены");
        }

        var curve = CreateCurve(segment.Curve, baseLevel);
        var height = ReadHeightFeet(document, vertical, baseLevel);
        var wall = Wall.Create(document, curve, wallType.Id, baseLevel.Id, height, 0, false, vertical.Structural);
        note = ApplyVerticalData(wall, vertical);
        return wall;
    }

    /// <summary>
    ///     Transfers the source vertical constraints to the created wall: the base offset, the top level
    ///     with its offset or the unconnected height. The top offset is set only on a top-constrained
    ///     wall: Revit keeps it read-only while the top constraint is «Unconnected». Each parameter is
    ///     best-effort — a parameter the document refuses to change is reported in the row instead of
    ///     dropping the created wall.
    /// </summary>
    private static string? ApplyVerticalData(Wall wall, WallVerticalData vertical)
    {
        var problems = new List<string>();
        TrySetParameter(wall, BuiltInParameter.WALL_BASE_OFFSET, vertical.BaseOffset, "базовое смещение", problems);

        if (vertical.TopLevelId > 0)
        {
            if (ElementIdCompat.TryCreate(vertical.TopLevelId, out var topLevelId) && topLevelId is not null)
            {
                TrySetElementId(wall, BuiltInParameter.WALL_HEIGHT_TYPE, topLevelId, "верхнее ограничение", problems);
                TrySetParameter(wall, BuiltInParameter.WALL_TOP_OFFSET, vertical.TopOffset, "верхнее смещение", problems);
            }
            else
            {
                problems.Add("верхнее ограничение");
            }
        }
        else
        {
            TrySetParameter(wall, BuiltInParameter.WALL_USER_HEIGHT_PARAM, vertical.UnconnectedHeight, "высота стены", problems);
        }

        return problems.Count == 0
            ? null
            : string.Concat("Вертикальные ограничения перенесены не полностью: ", string.Join("; ", problems), ".");
    }

    private static void TrySetParameter(
        Element element,
        BuiltInParameter builtInParameter,
        double value,
        string name,
        List<string> problems)
    {
        try
        {
            var parameter = element.FindParameter(builtInParameter);
            if (parameter is null || parameter.IsReadOnly)
            {
                problems.Add(name);
                return;
            }

            parameter.Set(value);
        }
        catch (Exception)
        {
            problems.Add(name);
        }
    }

    private static void TrySetElementId(
        Element element,
        BuiltInParameter builtInParameter,
        ElementId value,
        string name,
        List<string> problems)
    {
        try
        {
            var parameter = element.FindParameter(builtInParameter);
            if (parameter is null || parameter.IsReadOnly)
            {
                problems.Add(name);
                return;
            }

            parameter.Set(value);
        }
        catch (Exception)
        {
            problems.Add(name);
        }
    }

    /// <summary>
    ///     The height the created wall starts with: the source unconnected height, or — when that is not
    ///     readable — the distance between the source levels. <c>Wall.Create</c> rejects a non-positive
    ///     height, so a fallback height is used as the last resort.
    /// </summary>
    private static double ReadHeightFeet(Document document, WallVerticalData vertical, Level baseLevel)
    {
        if (vertical.UnconnectedHeight > MinimumHeightFeet) return vertical.UnconnectedHeight;

        if (vertical.TopLevelId > 0
            && ElementIdCompat.TryCreate(vertical.TopLevelId, out var topLevelId)
            && topLevelId is not null
            && topLevelId.ToElementOrDefault<Level>(document) is { } topLevel)
        {
            var height = topLevel.ProjectElevation - baseLevel.ProjectElevation + vertical.TopOffset - vertical.BaseOffset;
            if (height > MinimumHeightFeet) return height;
        }

        return FallbackHeightFeet;
    }

    /// <summary>Builds the Revit curve of an offset segment on the plane of the source base level.</summary>
    private static Curve CreateCurve(PlanCurve planCurve, Level baseLevel)
    {
        // The geometric plane of the level is its project elevation; Level.Elevation is measured from
        // the project base point and differs when the base point is displaced.
        var elevation = baseLevel.ProjectElevation;

        switch (planCurve)
        {
            case PlanLine line:
                return Line.CreateBound(
                    new XYZ(line.Start.X, line.Start.Y, elevation),
                    new XYZ(line.End.X, line.End.Y, elevation));
            case PlanArc arc:
                var midpoint = arc.PointAt(0.5);
                return Arc.Create(
                    new XYZ(arc.Start.X, arc.Start.Y, elevation),
                    new XYZ(arc.End.X, arc.End.Y, elevation),
                    new XYZ(midpoint.X, midpoint.Y, elevation));
            default:
                throw new InvalidOperationException(
                    string.Concat("Неподдерживаемая кривая контура: ", planCurve.Kind, "."));
        }
    }

    /// <summary>Resolves the wall type of the settings; a missing or non-basic type stops the run.</summary>
    private static WallType ResolveWallType(Document document, long wallTypeId)
    {
        var wallType = ContourCatalogService.ResolveWallType(document, wallTypeId);
        return wallType ?? throw new InvalidOperationException(
            "Выберите типоразмер стены контура: выбранный тип не найден или не является базовой стеной.");
    }

    /// <summary>Resolves the base level every source wall of the contour sits on.</summary>
    private static Level? ResolveBaseLevel(Document document, WallContourData wallData)
    {
        foreach (var vertical in wallData.VerticalData.Values)
        {
            if (!ElementIdCompat.TryCreate(vertical.BaseLevelId, out var levelId) || levelId is null) continue;
            if (levelId.ToElementOrDefault<Level>(document) is { } level) return level;
        }

        return null;
    }

    private static string LevelNameOf(WallContourData wallData, long wallId) =>
        wallData.VerticalData.TryGetValue(wallId, out var vertical) ? vertical.BaseLevelName : string.Empty;

    private static string SourceTypeNameOf(WallContourData wallData, long wallId) =>
        wallData.VerticalData.TryGetValue(wallId, out var vertical) ? vertical.SourceTypeName : string.Empty;

    private static RunRow CreateErrorRow(long wallId, string sourceTypeName, string message) =>
        new(wallId, sourceTypeName, 0, string.Empty, string.Empty, 0, BuildStatus.Error, message);

    private static RunRow ReplaceRow(RunRow row, BuildStatus status, string message) =>
        new(
            row.SourceWallId,
            row.SourceTypeName,
            row.CreatedWallId,
            row.WallTypeName,
            row.LevelName,
            row.LengthMeters,
            status,
            message);

    private static RunSnapshot CreateSnapshot(
        Document document,
        IReadOnlyList<RunRow> rows,
        int loopCount,
        int builtCount,
        IReadOnlyList<long> createdWallIds) =>
        new(DocumentIdentity.Key(document) ?? string.Empty, rows, loopCount, builtCount, createdWallIds);

    private static Document GetDocument(UIApplication application)
    {
        if (application is null) throw new ArgumentNullException(nameof(application));

        var uiDocument = application.ActiveUIDocument;
        if (uiDocument is null)
        {
            throw new InvalidOperationException("Откройте проект Revit и повторите команду: активный документ не найден.");
        }

        return uiDocument.Document;
    }

    /// <summary>One created wall: the row it fills and the note about the vertical data it received.</summary>
    private sealed class CreatedWall
    {
        public CreatedWall(int rowIndex, ElementId id, string? note)
        {
            RowIndex = rowIndex;
            Id = id;
            Note = note;
        }

        public int RowIndex { get; }

        public ElementId Id { get; }

        public string? Note { get; }
    }

    /// <summary>One offset segment of the plan and the row it fills.</summary>
    private sealed class PlannedSegment
    {
        public PlannedSegment(int rowIndex, OffsetSegment segment)
        {
            RowIndex = rowIndex;
            Segment = segment;
        }

        public int RowIndex { get; }

        public OffsetSegment Segment { get; }
    }

    /// <summary>The scan plan both passes share: the rows, the offset segments and the levels to build on.</summary>
    private sealed class BuildPlan
    {
        public BuildPlan(
            WallType wallType,
            Level? baseLevel,
            List<RunRow> rows,
            List<PlannedSegment> planned,
            int loopCount,
            WallContourData wallData)
        {
            WallType = wallType;
            BaseLevel = baseLevel;
            Rows = rows;
            Planned = planned;
            LoopCount = loopCount;
            WallData = wallData;
        }

        public WallType WallType { get; }

        public Level? BaseLevel { get; }

        public List<RunRow> Rows { get; }

        public List<PlannedSegment> Planned { get; }

        public int LoopCount { get; }

        public WallContourData WallData { get; }
    }
}
