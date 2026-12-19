using BimContour.Revit.Ui.Core.ElementFilter;
using BimContour.Revit.WallByFace.Core.Definitions;
using BimContour.Revit.WallByFace.Core.Results;

namespace BimContour.Revit.WallByFace.Models;

/// <summary>
///     One run of the «Контур стен» tab: the elements the filter selects, the source of the selection and
///     the offset the closed contour of their walls is built with.
/// </summary>
public sealed class RunRequest
{
    /// <summary>Creates the request.</summary>
    /// <param name="filter">The filter selecting the source walls.</param>
    /// <param name="scope">Where the filter looks: the whole project or the active view.</param>
    /// <param name="direction">Whether the contour is offset inward or outward.</param>
    /// <param name="mode">How the offset distance is measured.</param>
    /// <param name="distanceMillimeters">The offset distance from the source axis in millimetres.</param>
    /// <param name="wallTypeId">The type of the walls the contour is built of.</param>
    public RunRequest(
        ElementFilterDefinition filter,
        SourceScope scope,
        OffsetDirection direction,
        OffsetMode mode,
        double distanceMillimeters,
        long wallTypeId)
    {
        Filter = filter;
        Scope = scope;
        Direction = direction;
        Mode = mode;
        DistanceMillimeters = distanceMillimeters;
        WallTypeId = wallTypeId;
    }

    /// <summary>The filter selecting the source walls.</summary>
    public ElementFilterDefinition Filter { get; }

    /// <summary>Where the filter looks: the whole project or the active view.</summary>
    public SourceScope Scope { get; }

    /// <summary>Whether the contour is offset inward or outward.</summary>
    public OffsetDirection Direction { get; }

    /// <summary>How the offset distance is measured.</summary>
    public OffsetMode Mode { get; }

    /// <summary>The offset distance from the source axis in millimetres; ignored by the flush mode.</summary>
    public double DistanceMillimeters { get; }

    /// <summary>The type of the walls the contour is built of.</summary>
    public long WallTypeId { get; }
}

/// <summary>
///     One row of the «Контур стен» results table: one source wall segment and the offset wall built for
///     it, or the reason the segment did not become a contour wall.
/// </summary>
public sealed class RunRow
{
    /// <summary>Creates the row.</summary>
    /// <param name="sourceWallId">The source wall element id; zero when the row has no source wall.</param>
    /// <param name="sourceTypeName">The name of the source wall type; empty when unknown.</param>
    /// <param name="createdWallId">The created wall element id; zero when no wall was created.</param>
    /// <param name="wallTypeName">The name of the contour wall type; empty when unknown.</param>
    /// <param name="levelName">The name of the source walls' base level; empty when unknown.</param>
    /// <param name="lengthMeters">The length of the offset segment in metres; zero when unknown.</param>
    /// <param name="status">The outcome of the row.</param>
    /// <param name="message">The Russian explanation of a skip or an error; empty for a successful row.</param>
    public RunRow(
        long sourceWallId,
        string sourceTypeName,
        long createdWallId,
        string wallTypeName,
        string levelName,
        double lengthMeters,
        BuildStatus status,
        string message)
    {
        SourceWallId = sourceWallId;
        SourceTypeName = sourceTypeName;
        CreatedWallId = createdWallId;
        WallTypeName = wallTypeName;
        LevelName = levelName;
        LengthMeters = lengthMeters;
        Status = status;
        Message = message;
    }

    /// <summary>The source wall element id; zero when the row has no source wall.</summary>
    public long SourceWallId { get; }

    /// <summary>The name of the source wall type; empty when unknown.</summary>
    public string SourceTypeName { get; }

    /// <summary>The created contour wall element id; zero when no wall was created.</summary>
    public long CreatedWallId { get; }

    /// <summary>The name of the contour wall type; empty when unknown.</summary>
    public string WallTypeName { get; }

    /// <summary>The name of the source walls' base level; empty when unknown.</summary>
    public string LevelName { get; }

    /// <summary>The length of the offset segment (or the created wall) in metres; zero when unknown.</summary>
    public double LengthMeters { get; }

    /// <summary>The outcome of the row.</summary>
    public BuildStatus Status { get; }

    /// <summary>The localized caption of <see cref="Status" />, e.g. «Построено».</summary>
    public string StatusText => BuildText.StatusLabel(Status);

    /// <summary>The Russian explanation of a skip or an error; empty for a successful row.</summary>
    public string Message { get; }
}

/// <summary>
///     The outcome of one «Контур стен» <c>Scan</c> or <c>Build</c> run: the result rows, the number of
///     closed contours found and the walls the build created. The model is never changed by a scan.
/// </summary>
public sealed class RunSnapshot
{
    /// <summary>Creates the snapshot.</summary>
    /// <param name="documentKey">The <c>DocumentIdentity.Key</c> of the read document.</param>
    /// <param name="rows">The result rows, one per source wall or contour segment.</param>
    /// <param name="loopCount">The number of closed contours the walls form.</param>
    /// <param name="builtCount">The number of walls the run created; zero for a scan.</param>
    /// <param name="createdWallIds">The ids of the created walls; empty for a scan.</param>
    public RunSnapshot(
        string documentKey,
        IReadOnlyList<RunRow> rows,
        int loopCount,
        int builtCount,
        IReadOnlyList<long> createdWallIds)
    {
        if (rows is null) throw new ArgumentNullException(nameof(rows));
        if (createdWallIds is null) throw new ArgumentNullException(nameof(createdWallIds));

        DocumentKey = documentKey ?? string.Empty;
        Rows = rows.ToArray();
        LoopCount = loopCount;
        BuiltCount = builtCount;
        CreatedWallIds = createdWallIds.ToArray();
    }

    /// <summary>The <c>DocumentIdentity.Key</c> of the document the rows were read from.</summary>
    public string DocumentKey { get; }

    /// <summary>The result rows, in the order the walls were read and the contour segments were offset.</summary>
    public IReadOnlyList<RunRow> Rows { get; }

    /// <summary>The number of closed contours the walls form.</summary>
    public int LoopCount { get; }

    /// <summary>The number of walls the run created; zero for a scan.</summary>
    public int BuiltCount { get; }

    /// <summary>The ids of the walls the run created; empty for a scan.</summary>
    public IReadOnlyList<long> CreatedWallIds { get; }

    /// <summary>
    ///     The number of walls that reached an offset contour: the <c>Found</c> rows of a scan and the
    ///     <c>Built</c> rows of a build.
    /// </summary>
    public int FoundCount => Rows.Count(row => row.Status is BuildStatus.Found or BuildStatus.Built);

    /// <summary>The number of walls the run skipped: not a wall, too short, a stacked or a curtain wall.</summary>
    public int SkippedCount => Rows.Count(row => row.Status == BuildStatus.Skipped);

    /// <summary>The number of walls that failed: an unsupported axis, a foreign level, a failed offset.</summary>
    public int ErrorCount => Rows.Count(row => row.Status == BuildStatus.Error);

    /// <summary>The one-line Russian summary of the run, shown above the results table.</summary>
    public string Summary => ContourSummary.Describe(FoundCount, LoopCount, BuiltCount, SkippedCount, ErrorCount);
}
