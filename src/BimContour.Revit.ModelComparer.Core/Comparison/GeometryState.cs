namespace BimContour.Revit.ModelComparer.Core.Comparison;

/// <summary>
///     How the geometry of a matched element pair compares. The state is a dimension of its own:
///     it is evaluated for every matched pair independently of the classification code.
/// </summary>
public enum GeometryState
{
    /// <summary>The pair has no second side (an element exists in one model only), so nothing is compared.</summary>
    NotCompared,

    /// <summary>The fingerprint of a side is missing — the geometry could not be read or was not read.</summary>
    Unavailable,

    /// <summary>The fingerprints agree within the comparison tolerance.</summary>
    Equal,

    /// <summary>The fingerprints differ: the bounds or the volume changed.</summary>
    Changed
}
