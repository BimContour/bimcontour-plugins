using System;

namespace BimContour.Revit.WallByFace.Core.Targets;

/// <summary>
///     Which edges of a source element become hosted profiles: the bottom (eave) edges or every
///     non-vertical edge of the contour, plus the smallest accepted edge length and the endpoint
///     tolerance.
/// </summary>
public sealed class EdgeRule
{
    /// <summary>
    ///     The default endpoint tolerance, in metres (2 mm): how far a corner may move between two
    ///     geometry reads and still count as the same corner.
    /// </summary>
    public const double DefaultToleranceMeters = 0.002;

    /// <summary>The default smallest accepted edge length, in metres (1 mm).</summary>
    public const double DefaultMinimumLengthMeters = 0.001;

    /// <summary>Creates the rule.</summary>
    /// <param name="mode">The bottom edges or the whole contour of the element.</param>
    /// <param name="minimumLengthMeters">
    ///     The smallest edge length accepted, in metres; tinier tessellation slivers are skipped.
    /// </param>
    /// <param name="toleranceMeters">
    ///     How far an edge endpoint may deviate from the element minimum elevation, or how far two
    ///     endpoints of a chain may deviate from each other, in metres.
    /// </param>
    public EdgeRule(
        EdgeMode mode,
        double minimumLengthMeters = DefaultMinimumLengthMeters,
        double toleranceMeters = DefaultToleranceMeters)
    {
        if (double.IsNaN(minimumLengthMeters) || double.IsInfinity(minimumLengthMeters))
            throw new ArgumentOutOfRangeException(nameof(minimumLengthMeters));
        if (double.IsNaN(toleranceMeters) || double.IsInfinity(toleranceMeters))
            throw new ArgumentOutOfRangeException(nameof(toleranceMeters));

        Mode = mode;
        MinimumLengthMeters = Math.Max(minimumLengthMeters, 0);
        ToleranceMeters = Math.Max(toleranceMeters, 0);
    }

    /// <summary>The bottom edges or the whole contour of the element.</summary>
    public EdgeMode Mode { get; }

    /// <summary>The smallest edge length accepted, in metres.</summary>
    public double MinimumLengthMeters { get; }

    /// <summary>The endpoint tolerance of the selection and of the chain building, in metres.</summary>
    public double ToleranceMeters { get; }
}
