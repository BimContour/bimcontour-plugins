namespace BimContour.Revit.DuplicateFinder.Core.Detection;

/// <summary>
///     The measurement of one pair of boxes: whether the elements are geometric duplicates, how far
///     apart their centres and sizes are (feet) and how much of the smaller box the two share.
/// </summary>
public sealed class BoxMatch
{
    /// <summary>Creates a match measurement.</summary>
    /// <param name="isMatch">Whether the boxes coincide within the tolerance.</param>
    /// <param name="centerDeviation">The largest centre offset over the axes, in feet.</param>
    /// <param name="sizeDeviation">The largest size difference over the axes, in feet.</param>
    /// <param name="overlapRatio">The shared volume relative to the smaller box, from 0 to 1.</param>
    public BoxMatch(bool isMatch, double centerDeviation, double sizeDeviation, double overlapRatio)
    {
        IsMatch = isMatch;
        CenterDeviation = centerDeviation;
        SizeDeviation = sizeDeviation;
        OverlapRatio = overlapRatio;
    }

    /// <summary>Whether the boxes coincide within the tolerance, i.e. the elements are duplicates.</summary>
    public bool IsMatch { get; }

    /// <summary>The largest centre offset over the axes, in feet.</summary>
    public double CenterDeviation { get; }

    /// <summary>The largest size difference over the axes, in feet.</summary>
    public double SizeDeviation { get; }

    /// <summary>The shared volume relative to the smaller box, from 0 to 1.</summary>
    public double OverlapRatio { get; }

    /// <summary>A non-match without any measurement (one of the boxes is empty).</summary>
    public static BoxMatch None { get; } = new(false, double.PositiveInfinity, double.PositiveInfinity, 0);

    /// <inheritdoc />
    public override string ToString() =>
        $"{nameof(IsMatch)}={IsMatch}, centre={CenterDeviation:0.####} ft, size={SizeDeviation:0.####} ft, overlap={OverlapRatio:P0}";
}
