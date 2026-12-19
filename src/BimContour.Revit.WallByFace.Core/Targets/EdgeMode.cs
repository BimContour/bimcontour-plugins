namespace BimContour.Revit.WallByFace.Core.Targets;

/// <summary>
///     Which edges of a source element become hosted profiles. The value is stored in the settings file
///     as <see cref="int" />, so an old settings file keeps loading: the bottom edges keep the default
///     zero.
/// </summary>
public enum EdgeMode
{
    /// <summary>
    ///     The bottom (eave) edges only: both endpoints of the edge lie at the lowest elevation of the
    ///     element. This is the eave line a fascia and a gutter run along.
    /// </summary>
    Bottom = 0,

    /// <summary>
    ///     Every non-vertical edge of the element: the whole contour, the bottom eave and the ridge and
    ///     rake edges together.
    /// </summary>
    Contour = 1
}
