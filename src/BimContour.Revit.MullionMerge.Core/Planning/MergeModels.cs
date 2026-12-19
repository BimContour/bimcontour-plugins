using System.Collections.Generic;

namespace BimContour.Revit.MullionMerge.Core.Planning;

/// <summary>Vertical extents and type of one modeled curtain-wall panel.</summary>
public sealed record PanelSnapshot(long Id, string TypeName, double MinZ, double MaxZ);

/// <summary>Which side of the removed line contains the surviving panel.</summary>
public enum MergeDirection
{
    /// <summary>The lower panel survives and expands upward (the upper panel is removed).</summary>
    Up,

    /// <summary>The upper panel survives and expands downward (the lower panel is removed).</summary>
    Down
}

/// <summary>One horizontal curtain grid line and its segment composition.</summary>
public sealed record GridLineSnapshot(
    long Id,
    double StartZ,
    double EndZ,
    double Elevation,
    int ExistingSegmentCount,
    int SkippedSegmentCount);

/// <summary>Type and geometry of a curtain-wall mullion.</summary>
public sealed record MullionSnapshot(long Id, string TypeName, double StartZ, double EndZ, double Length);

/// <summary>Plain snapshot of one curtain wall for the rule evaluator.</summary>
public sealed record CurtainWallSnapshot(
    long WallId,
    string TypeName,
    double MinZ,
    double MaxZ,
    IReadOnlyList<PanelSnapshot> Panels,
    IReadOnlyList<GridLineSnapshot> GridLines,
    IReadOnlyList<MullionSnapshot> Mullions);

/// <summary>A single-bay grid line that the rule has selected for removal.</summary>
public sealed record MergeCandidate(
    long WallId,
    long GridLineId,
    double Elevation,
    IReadOnlyList<long> LowerPanelIds,
    IReadOnlyList<long> UpperPanelIds,
    IReadOnlyList<long> MullionIds,
    MergeDirection Direction = MergeDirection.Up);

/// <summary>The evaluator outcome: either a candidate or a user-facing skip reason.</summary>
public sealed record MergeDecision(MergeCandidate? Candidate, string Reason)
{
    public bool IsMatch => Candidate is not null;
}
