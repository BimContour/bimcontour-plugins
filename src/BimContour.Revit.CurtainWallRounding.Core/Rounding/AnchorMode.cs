namespace BimContour.Revit.CurtainWallRounding.Core.Rounding;

/// <summary>Which part of the curtain wall location line stays in place during rounding.</summary>
public enum AnchorMode
{
    /// <summary>
    ///     Keep the start point fixed and move the end point. When a geometric constraint keeps the
    ///     end point in place, retry with the end point fixed and the start point moved.
    /// </summary>
    Auto,

    /// <summary>Keep the start point of the location line fixed and move its end point.</summary>
    Start,

    /// <summary>Keep the end point of the location line fixed and move its start point.</summary>
    End,

    /// <summary>Keep the midpoint of the location line fixed and move both endpoints.</summary>
    Center
}
