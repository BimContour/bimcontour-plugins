namespace BimContour.Revit.DuplicateFinder.Core.Detection;

/// <summary>
///     The measurement of one pair of element axes: whether the elements lie on the same axis, how the
///     axes diverge (degrees and feet) and how much of the shorter axis the two share.
/// </summary>
public sealed class AxisMatch
{
    /// <summary>Creates a match measurement.</summary>
    /// <param name="isMatch">Whether the axes coincide within the tolerance.</param>
    /// <param name="angleDegrees">The angle between the axis directions, in degrees.</param>
    /// <param name="distance">The smallest distance between the axis segments, in feet.</param>
    /// <param name="overlapRatio">The shared length relative to the shorter axis, from 0 to 1.</param>
    public AxisMatch(bool isMatch, double angleDegrees, double distance, double overlapRatio)
    {
        IsMatch = isMatch;
        AngleDegrees = angleDegrees;
        Distance = distance;
        OverlapRatio = overlapRatio;
    }

    /// <summary>Whether the axes coincide within the tolerance, i.e. the elements are duplicates.</summary>
    public bool IsMatch { get; }

    /// <summary>The angle between the axis directions, in degrees.</summary>
    public double AngleDegrees { get; }

    /// <summary>The smallest distance between the axis segments, in feet.</summary>
    public double Distance { get; }

    /// <summary>The shared length relative to the shorter axis, from 0 to 1.</summary>
    public double OverlapRatio { get; }

    /// <summary>A non-match without any measurement (one of the axes is missing).</summary>
    public static AxisMatch None { get; } = new(false, double.PositiveInfinity, double.PositiveInfinity, 0);

    /// <inheritdoc />
    public override string ToString() =>
        $"{nameof(IsMatch)}={IsMatch}, angle={AngleDegrees:0.###}°, distance={Distance:0.####} ft, overlap={OverlapRatio:P0}";
}
