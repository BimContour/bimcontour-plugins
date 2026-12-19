using System;
using System.Collections.Generic;
using BimContour.Revit.WallByFace.Core.Contours;
using BimContour.Revit.WallByFace.Core.Geometry;
using BimContour.Revit.WallByFace.Core.Results;

namespace BimContour.Revit.WallByFace.Core.Offsetting;

/// <summary>
///     Offsets an assembled wall contour to one of its sides: every source axis is shifted by its own
///     signed distance, and the neighbouring offset curves are joined by the intersection of their
///     infinite line or circle so that corners are closed exactly. The result is the axis contour of the
///     new walls.
/// </summary>
/// <remarks>
///     The engine expects the interior of the contour to be on the left of its traversal (as
///     <see cref="ContourChainBuilder" /> produces it); a clockwise contour is normalized first. A too
///     large offset is reported as <see cref="OffsetLoopResult.Failure" /> with a user-facing reason and
///     never throws.
/// </remarks>
public static class LoopOffsetEngine
{
    private const double MinimumSegmentLength = 1e-6;
    private const double JointTolerance = 1e-6;
    private const double TangentTolerance = 1e-9;
    private const double ParallelTolerance = 1e-12;

    /// <summary>Offsets the contour to the requested side.</summary>
    /// <param name="loop">The assembled contour; its interior is expected on the left of the traversal.</param>
    /// <param name="request">The offset parameters of the run.</param>
    /// <returns>The offset contour, or the user-facing reason it could not be built.</returns>
    public static OffsetLoopResult Offset(ContourLoop loop, OffsetRequest request)
    {
        if (loop is null) throw new ArgumentNullException(nameof(loop));
        if (request is null) throw new ArgumentNullException(nameof(request));

        var normalizedLoop = loop.SignedArea < 0.0 ? loop.AsCounterClockwise() : loop;
        var segments = normalizedLoop.Segments;
        var count = segments.Count;
        if (count == 0) return OffsetLoopResult.Failure(ContourText.EmptyLoop());

        var distances = new double[count];
        var offsetCurves = new PlanCurve[count];
        for (var index = 0; index < count; index++)
        {
            var wallId = segments[index].Source.WallId;
            distances[index] = request.SignedDistanceFor(segments[index].Source.Thickness);
            try
            {
                offsetCurves[index] = segments[index].Curve.Offset(distances[index]);
            }
            catch (ArgumentException)
            {
                return OffsetLoopResult.Failure(ContourText.ArcCollapsed(wallId), wallId);
            }
        }

        var vertices = new PlanPoint[count];
        for (var index = 0; index < count; index++)
        {
            var previous = index == 0 ? count - 1 : index - 1;
            var resolved = ResolveJoint(
                segments[previous],
                segments[index],
                offsetCurves[previous],
                offsetCurves[index],
                distances[previous],
                distances[index]);

            if (resolved is null)
            {
                return OffsetLoopResult.Failure(
                    ContourText.JointNotResolved(
                        segments[previous].Source.WallId,
                        segments[index].Source.WallId),
                    segments[index].Source.WallId);
            }

            vertices[index] = resolved.Value;
        }

        var offsetSegments = new List<OffsetSegment>(count);
        for (var index = 0; index < count; index++)
        {
            var source = segments[index];
            var wallId = source.Source.WallId;
            var next = index == count - 1 ? 0 : index + 1;

            PlanCurve trimmed;
            try
            {
                trimmed = Trim(offsetCurves[index], vertices[index], vertices[next]);
            }
            catch (ArgumentException)
            {
                return OffsetLoopResult.Failure(ContourText.SegmentTooShort(wallId), wallId);
            }

            if (trimmed.Length <= MinimumSegmentLength)
                return OffsetLoopResult.Failure(ContourText.SegmentTooShort(wallId), wallId);

            if (trimmed.TangentAt(0.5).Dot(offsetCurves[index].TangentAt(0.5)) <= 0.0)
                return OffsetLoopResult.Failure(ContourText.SegmentInverted(wallId), wallId);

            offsetSegments.Add(new OffsetSegment(source, trimmed, distances[index]));
        }

        var selfIntersectionWallId = FindSelfIntersection(offsetSegments);
        if (selfIntersectionWallId is long selfIntersection)
        {
            return OffsetLoopResult.Failure(
                ContourText.SelfIntersection(selfIntersection),
                selfIntersection);
        }

        return OffsetLoopResult.Success(new OffsetLoop(normalizedLoop, offsetSegments));
    }

    /// <summary>
    ///     Resolves the vertex between two neighbouring offset curves: for a G1 smooth joint with equal
    ///     distances the offset image of the shared source vertex is used, otherwise the intersection of
    ///     the infinite curves closest to the expected point.
    /// </summary>
    private static PlanPoint? ResolveJoint(
        LoopSegment previousSource,
        LoopSegment currentSource,
        PlanCurve previousCurve,
        PlanCurve currentCurve,
        double previousDistance,
        double currentDistance)
    {
        var expected = PlanPoint.Midpoint(previousCurve.End, currentCurve.Start);

        if (Math.Abs(previousDistance - currentDistance) <= ParallelTolerance &&
            previousSource.Curve.IsTangentTo(currentSource.Curve, TangentTolerance) &&
            previousCurve.End.IsAlmostEqual(currentCurve.Start, JointTolerance))
        {
            return expected;
        }

        var candidates = IntersectCurves(previousCurve, currentCurve);
        if (candidates.Count == 0) return null;

        var best = candidates[0];
        var bestDistance = best.DistanceTo(expected);
        for (var index = 1; index < candidates.Count; index++)
        {
            var distance = candidates[index].DistanceTo(expected);
            if (distance >= bestDistance) continue;

            best = candidates[index];
            bestDistance = distance;
        }

        return best;
    }

    /// <summary>Trims the offset curve to the resolved start and end vertices.</summary>
    private static PlanCurve Trim(PlanCurve curve, PlanPoint start, PlanPoint end)
    {
        switch (curve)
        {
            case PlanLine:
                return new PlanLine(start, end);
            case PlanArc arc:
                return new PlanArc(arc.Center, arc.Radius, start, end, arc.IsCounterClockwise);
            default:
                throw new InvalidOperationException($"Неподдерживаемая кривая смещения: {curve.Kind}.");
        }
    }

    /// <summary>Finds a self-intersection of an offset contour built from straight segments only.</summary>
    /// <returns>The wall id of the first intersecting segment, or <see langword="null" />.</returns>
    private static long? FindSelfIntersection(IReadOnlyList<OffsetSegment> segments)
    {
        for (var index = 0; index < segments.Count; index++)
        {
            if (segments[index].Curve is not PlanLine) return null;
        }

        for (var first = 0; first < segments.Count; first++)
        {
            var firstLine = (PlanLine)segments[first].Curve;
            for (var second = first + 1; second < segments.Count; second++)
            {
                var adjacent = second == first + 1 || (first == 0 && second == segments.Count - 1);
                if (adjacent) continue;

                var secondLine = (PlanLine)segments[second].Curve;
                if (!ProperlyIntersect(firstLine, secondLine)) continue;

                return segments[first].Source.Source.WallId;
            }
        }

        return null;
    }

    private static List<PlanPoint> IntersectCurves(PlanCurve first, PlanCurve second)
    {
        switch (first)
        {
            case PlanLine firstLine when second is PlanLine secondLine:
                return IntersectLines(firstLine, secondLine);
            case PlanLine line when second is PlanArc arc:
                return IntersectLineCircle(line, arc);
            case PlanArc arc when second is PlanLine line:
                return IntersectLineCircle(line, arc);
            case PlanArc firstArc when second is PlanArc secondArc:
                return IntersectCircles(firstArc, secondArc);
            default:
                return new List<PlanPoint>();
        }
    }

    private static List<PlanPoint> IntersectLines(PlanLine first, PlanLine second)
    {
        var direction = first.End - first.Start;
        var otherDirection = second.End - second.Start;
        var denominator = direction.Cross(otherDirection);
        if (Math.Abs(denominator) <= ParallelTolerance) return new List<PlanPoint>();

        var offset = second.Start - first.Start;
        var parameter = offset.Cross(otherDirection) / denominator;
        return new List<PlanPoint> { first.Start + direction * parameter };
    }

    private static List<PlanPoint> IntersectLineCircle(PlanLine line, PlanArc arc)
    {
        var direction = line.End - line.Start;
        var offset = line.Start - arc.Center;
        var quadratic = direction.Dot(direction);
        if (quadratic <= ParallelTolerance) return new List<PlanPoint>();

        var linear = 2.0 * offset.Dot(direction);
        var constant = offset.Dot(offset) - arc.Radius * arc.Radius;
        var discriminant = linear * linear - 4.0 * quadratic * constant;
        var scale = quadratic * Math.Max(1.0, arc.Radius * arc.Radius);
        if (discriminant < -ParallelTolerance * scale) return new List<PlanPoint>();
        if (discriminant < 0.0) discriminant = 0.0;

        var root = Math.Sqrt(discriminant);
        var firstParameter = (-linear - root) / (2.0 * quadratic);
        var points = new List<PlanPoint>(2) { line.Start + direction * firstParameter };
        if (root <= ParallelTolerance) return points;

        var secondParameter = (-linear + root) / (2.0 * quadratic);
        points.Add(line.Start + direction * secondParameter);
        return points;
    }

    private static List<PlanPoint> IntersectCircles(PlanArc first, PlanArc second)
    {
        var delta = second.Center - first.Center;
        var distance = delta.Length;
        if (distance <= ParallelTolerance) return new List<PlanPoint>();

        var unit = delta * (1.0 / distance);
        var along = (first.Radius * first.Radius - second.Radius * second.Radius + distance * distance)
                    / (2.0 * distance);
        var heightSquared = first.Radius * first.Radius - along * along;
        var scale = Math.Max(first.Radius, second.Radius);
        if (heightSquared < -ParallelTolerance * scale * scale) return new List<PlanPoint>();
        if (heightSquared < 0.0) heightSquared = 0.0;

        var basePoint = first.Center + unit * along;
        var height = Math.Sqrt(heightSquared);
        if (height <= ParallelTolerance) return new List<PlanPoint> { basePoint };

        var perpendicular = new PlanPoint(-unit.Y, unit.X);
        return new List<PlanPoint>
        {
            basePoint + perpendicular * height,
            basePoint - perpendicular * height
        };
    }

    private static bool ProperlyIntersect(PlanLine first, PlanLine second)
    {
        var firstDirection = first.End - first.Start;
        var secondDirection = second.End - second.Start;
        var denominator = firstDirection.Cross(secondDirection);
        if (Math.Abs(denominator) <= ParallelTolerance) return false;

        var delta = second.Start - first.Start;
        var firstParameter = delta.Cross(secondDirection) / denominator;
        var secondParameter = delta.Cross(firstDirection) / denominator;
        const double margin = 1e-9;
        return firstParameter > margin &&
               firstParameter < 1.0 - margin &&
               secondParameter > margin &&
               secondParameter < 1.0 - margin;
    }
}
