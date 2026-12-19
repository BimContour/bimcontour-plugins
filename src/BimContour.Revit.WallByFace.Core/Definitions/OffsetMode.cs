namespace BimContour.Revit.WallByFace.Core.Definitions;

/// <summary>How the offset distance is measured from the source wall.</summary>
public enum OffsetMode
{
    /// <summary>The new wall touches the source wall face: the offset is the half of both thicknesses.</summary>
    Flush = 0,

    /// <summary>The new wall axis is offset from the source wall axis by the explicit distance.</summary>
    Centerline = 1
}
