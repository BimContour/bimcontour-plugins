namespace BimContour.Revit.WallByFace.Core.Definitions;

/// <summary>The default values of the wall contour plugin.</summary>
public static class ContourDefaults
{
    /// <summary>
    ///     The default endpoint stitching tolerance in feet: 0.1 mm. Wall axes read from Revit do not
    ///     meet exactly, so the endpoints closer than this tolerance are merged into one node.
    /// </summary>
    public const double EndpointToleranceFeet = 0.1 / 304.8;
}
