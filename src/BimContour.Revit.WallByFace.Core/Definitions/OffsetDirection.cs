namespace BimContour.Revit.WallByFace.Core.Definitions;

/// <summary>The side of the source wall contour the new contour is offset to.</summary>
public enum OffsetDirection
{
    /// <summary>The new contour lies inside the source contour.</summary>
    Inside = 0,

    /// <summary>The new contour lies outside the source contour.</summary>
    Outside = 1
}
