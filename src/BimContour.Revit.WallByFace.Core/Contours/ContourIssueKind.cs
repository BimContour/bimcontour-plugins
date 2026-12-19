namespace BimContour.Revit.WallByFace.Core.Contours;

/// <summary>The kinds of problems the contour builder reports.</summary>
public enum ContourIssueKind
{
    /// <summary>A chain of walls has a free end: the contour is not closed.</summary>
    OpenChain = 0,

    /// <summary>More than two walls meet at one point: the contour is ambiguous there.</summary>
    Branch = 1,

    /// <summary>A wall axis has (almost) zero length.</summary>
    Degenerate = 2,

    /// <summary>The same wall is a part of the filter result twice.</summary>
    DuplicateWall = 3,

    /// <summary>A closed loop contains too few segments to be a contour.</summary>
    TooFewWalls = 4
}
