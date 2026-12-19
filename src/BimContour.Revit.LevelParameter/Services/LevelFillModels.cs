using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Definitions;

namespace BimContour.Revit.LevelParameter.Services;

/// <summary>
///     Shared limits and result-row construction for the fill, so the applier and the writer do not
///     depend on each other.
/// </summary>
internal static class LevelFillResults
{
    /// <summary>
    ///     How many element ids are kept in each log list — per level for failed writes, one shared
    ///     list for missing parameters, undetermined levels, fallbacks to the level below and not
    ///     configured elements; enough to identify, not to flood.
    /// </summary>
    public const int MaxLoggedIds = 10;

    /// <summary>
    ///     Builds a result row for one element; the category and name identify the row in the table.
    /// </summary>
    public static ElementResult CreateResult(
        Element element,
        ElementStatus status,
        string writtenValue,
        string reason) =>
        new(
            element.Id.ToLong(),
            element.Category?.Name ?? string.Empty,
            element.Name,
            status,
            writtenValue,
            reason);

    /// <summary>
    ///     Returns the row with its reason replaced, so a successful write can carry the note that
    ///     explains where its value came from.
    /// </summary>
    public static ElementResult WithReason(ElementResult result, string reason) =>
        new(
            result.ElementId,
            result.Category,
            result.ElementName,
            result.Status,
            result.WrittenValue,
            reason);
}

/// <summary>
///     One included level assignment resolved against the document, with its own run counters.
/// </summary>
internal sealed class LevelTarget
{
    public LevelTarget(LevelAssignment assignment, Level level)
    {
        Assignment = assignment;
        Level = level;
    }

    public LevelAssignment Assignment { get; }

    public Level Level { get; }

    public FillCounters Counters { get; } = new();

    public List<long> FailedIds { get; } = new();
}

/// <summary>
///     Per-run counters, summed into the summary returned by the fill.
/// </summary>
internal sealed class FillCounters
{
    public int Applied;
    public int Converted;
    public int Unchanged;
    public int MissingParameter;
    public int ReadOnly;
    public int Failed;
    public int MissingLevels;
    public int Moved;
    public int UndeterminedLevel;
    public int NotConfigured;
    public int FallbackBelow;
    public int Excluded;

    public void Add(WriteOutcome outcome)
    {
        switch (outcome)
        {
            case WriteOutcome.Applied:
                Applied++;
                break;
            case WriteOutcome.Converted:
                Converted++;
                break;
            case WriteOutcome.Unchanged:
                Unchanged++;
                break;
            default:
                Failed++;
                break;
        }
    }

    /// <summary>
    ///     Moves the applied/unchanged counts into <see cref="Failed"/>: used when Revit rolls the
    ///     whole transaction back — no write persisted, so the summary must not report successes.
    /// </summary>
    public void MoveAppliedToFailed()
    {
        Failed += Applied + Converted + Unchanged;
        Applied = 0;
        Converted = 0;
        Unchanged = 0;
    }

    public void Add(FillCounters other)
    {
        Applied += other.Applied;
        Converted += other.Converted;
        Unchanged += other.Unchanged;
        MissingParameter += other.MissingParameter;
        ReadOnly += other.ReadOnly;
        Failed += other.Failed;
        MissingLevels += other.MissingLevels;
        Moved += other.Moved;
        UndeterminedLevel += other.UndeterminedLevel;
        NotConfigured += other.NotConfigured;
        FallbackBelow += other.FallbackBelow;
        Excluded += other.Excluded;
    }

    public ApplySummary ToSummary(IReadOnlyList<ElementResult> elements, bool documentSaved) =>
        new(Applied, Converted, Unchanged, MissingParameter, ReadOnly, Failed, MissingLevels, Moved, NotConfigured, documentSaved, elements, UndeterminedLevel, Excluded, FallbackBelow);
}
