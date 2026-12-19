using System;
using System.Collections.Generic;

namespace BimContour.Revit.WallByFace.Core.Faces;

/// <summary>
///     Covers the bottom-edge arcs of one group of faces with a single arc: the shortest arc of the
///     segments' common direction that contains every segment, the gaps between them included.
/// </summary>
public static class ArcSpanSelector
{
    /// <summary>
    ///     The smallest sweep, in radians, that still counts as an arc: a segment whose middle point is
    ///     closer to its start point than this, or whose sweep is smaller, is degenerate; a covering arc
    ///     that falls short of a full turn by less than this is a full circle.
    /// </summary>
    public const double MinimumSweepRadians = 1e-9;

    private const double FullTurnRadians = 2.0 * Math.PI;

    /// <summary>
    ///     Covers the segments with the shortest arc of their common direction: every segment lies
    ///     inside the arc, and the gaps between the segments lie inside it as well.
    /// </summary>
    /// <param name="segments">The bottom-edge arcs of the faces of one group.</param>
    /// <param name="span">
    ///     When this method returns, contains the covering arc, running from its start angle with a
    ///     positive sweep; unspecified when the method returns <see langword="false" />.
    /// </param>
    /// <returns>
    ///     <see langword="true" /> if all segments share one direction and one arc shorter than a full
    ///     turn contains them; otherwise, <see langword="false" />.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="segments" /> is <see langword="null" />.</exception>
    /// <remarks>
    ///     The direction of a segment is the sign of <c>sin(middle − start)</c>, which is correct for
    ///     the sweep midpoint a <see cref="ArcSegment" /> contract requires. A segment is degenerate
    ///     when its middle point is less than <see cref="MinimumSweepRadians" /> away from its start
    ///     point or when its sweep is smaller than that. Segments of opposite directions are rejected,
    ///     and so are segments whose shortest covering arc is a full turn.
    /// </remarks>
    public static bool TryCover(IReadOnlyList<ArcSegment> segments, out ArcSpan span)
    {
        if (segments is null) throw new ArgumentNullException(nameof(segments));

        span = default;
        if (segments.Count == 0) return false;

        var firstSegment = segments[0];
        var firstTurn = Math.Sin(firstSegment.MiddleAngleRadians - firstSegment.StartAngleRadians);
        if (Math.Abs(firstTurn) < MinimumSweepRadians) return false;

        var counterClockwise = firstTurn > 0;
        var starts = new double[segments.Count];
        var sweeps = new double[segments.Count];

        for (var index = 0; index < segments.Count; index++)
        {
            var segment = segments[index];
            var turn = Math.Sin(segment.MiddleAngleRadians - segment.StartAngleRadians);
            if (Math.Abs(turn) < MinimumSweepRadians) return false;

            var isCounterClockwise = turn > 0;
            if (isCounterClockwise != counterClockwise) return false;

            var sweep = isCounterClockwise
                ? Normalize(segment.EndAngleRadians - segment.StartAngleRadians)
                : Normalize(segment.StartAngleRadians - segment.EndAngleRadians);
            if (sweep < MinimumSweepRadians) return false;

            starts[index] = Normalize(isCounterClockwise ? segment.StartAngleRadians : -segment.StartAngleRadians);
            sweeps[index] = sweep;
        }

        var bestStart = 0.0;
        var bestSweep = FullTurnRadians;
        for (var candidateIndex = 0; candidateIndex < starts.Length; candidateIndex++)
        {
            var candidate = starts[candidateIndex];
            var sweep = 0.0;
            for (var index = 0; index < starts.Length; index++)
            {
                var offset = Normalize(starts[index] - candidate);
                var length = offset + sweeps[index];
                if (length > sweep) sweep = length;
            }

            if (sweep < bestSweep)
            {
                bestSweep = sweep;
                bestStart = candidate;
            }
        }

        if (bestSweep >= FullTurnRadians - MinimumSweepRadians) return false;

        span = new ArcSpan(bestStart, bestStart + bestSweep, counterClockwise);
        return true;
    }

    private static double Normalize(double radians)
    {
        var turn = radians % FullTurnRadians;
        if (turn <= 0) turn += FullTurnRadians;

        return turn >= FullTurnRadians ? 0.0 : turn;
    }
}
