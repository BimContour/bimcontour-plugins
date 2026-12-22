namespace BimContour.Revit.CurtainWallRounding.Core.Rounding;

/// <summary>How a curtain wall length is rounded to a multiple of five millimetres.</summary>
public enum RoundingDirection
{
    /// <summary>To the nearest multiple; exact halves go away from zero.</summary>
    Nearest,

    /// <summary>Up to the next multiple when the length is not already a multiple.</summary>
    Up,

    /// <summary>Down to the previous multiple when the length is not already a multiple.</summary>
    Down
}
