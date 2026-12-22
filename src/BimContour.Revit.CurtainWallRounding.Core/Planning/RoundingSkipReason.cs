namespace BimContour.Revit.CurtainWallRounding.Core.Planning;

/// <summary>Why the planner leaves a curtain wall out of the rounding run.</summary>
public enum RoundingSkipReason
{
    /// <summary>The wall is not skipped.</summary>
    None,

    /// <summary>The location line is not a straight segment; only straight curtain walls are rounded.</summary>
    NotStraight,

    /// <summary>The wall length could not be read as a finite non-negative number.</summary>
    InvalidLength,

    /// <summary>Rounding down would give a zero or negative length.</summary>
    NonPositiveTarget
}
