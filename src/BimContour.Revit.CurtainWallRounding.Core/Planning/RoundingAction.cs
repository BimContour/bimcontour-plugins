namespace BimContour.Revit.CurtainWallRounding.Core.Planning;

/// <summary>The decision of the planner for one curtain wall.</summary>
public enum RoundingAction
{
    /// <summary>The length is not a multiple yet and the geometry has to be changed.</summary>
    Round,

    /// <summary>The length is already a multiple within the tolerance; the wall is left alone.</summary>
    Unchanged,

    /// <summary>The wall cannot be rounded; <see cref="RoundingSkipReason" /> says why.</summary>
    Skip
}
