using System;
using Autodesk.Revit.DB;
using BimContour.Revit.SmartContour.Core;
using BimContour.Revit.SmartContour.Core.Dimensions;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Services;

/// <summary>
///     Resolves the Revit reference of a chain tick. An axis tick resolves to the grid. A contour tick
///     prefers a face whose plan segment ends at the tick; if none ends there, it accepts a
///     perpendicular face whose plane passes through the tick (the way a person snaps to a face
///     plane), but not one farther than the reference distance. Only a face normal parallel to the
///     chain direction is admissible: a longitudinal face makes a degenerate, invisible dimension.
/// </summary>
public static class DimensionTickReferenceResolver
{
    private static readonly double VertexSnapToleranceFeet = SmartContourUnits.MillimetersToFeet(10.0);
    private static readonly double MaxReferenceDistanceFeet = SmartContourUnits.MillimetersToFeet(5000.0);

    /// <summary>Resolves the reference, or returns null with the reason in <paramref name="miss" />.</summary>
    public static Reference? Resolve(
        DimensionChainPoint tick,
        DimensionReferenceSet references,
        PlanPoint chainDirection,
        DimensionChainOptions options,
        out string miss)
    {
        if (tick is null) throw new ArgumentNullException(nameof(tick));
        if (references is null) throw new ArgumentNullException(nameof(references));
        if (options is null) throw new ArgumentNullException(nameof(options));

        if (tick.AxisIndex >= 0 && tick.AxisIndex < references.Axes.Count)
        {
            miss = string.Empty;
            return new Reference(references.Axes[tick.AxisIndex].Grid);
        }

        var direction = Normalize(chainDirection);
        if (Math.Abs(direction.X) <= 1e-12 && Math.Abs(direction.Y) <= 1e-12)
        {
            miss = "направление цепочки вырождено";
            return null;
        }

        var vertexMatch = ResolveByVertex(tick, references, direction, options);
        if (vertexMatch is not null)
        {
            miss = string.Empty;
            return vertexMatch;
        }

        var planeMatch = ResolveByPlane(tick, references, direction, options);
        if (planeMatch is not null)
        {
            miss = string.Empty;
            return planeMatch;
        }

        miss = "нет перпендикулярной грани";
        return null;
    }

    /// <summary>The stable key of a reference for duplicate detection.</summary>
    public static string StableKey(Reference reference, Document document)
    {
        try
        {
            return reference.ConvertToStableRepresentation(document);
        }
        catch (Exception)
        {
            return $"{reference.ElementId.ToLong()}:{reference.ElementReferenceType}";
        }
    }

    private static Reference? ResolveByVertex(
        DimensionChainPoint tick,
        DimensionReferenceSet references,
        PlanPoint direction,
        DimensionChainOptions options)
    {
        Reference? best = null;
        var bestScore = -1.0;
        foreach (var face in references.Faces)
        {
            if (!face.Segment.IsNearEndpoint(tick.GeometryPoint, VertexSnapToleranceFeet)) continue;
            if (!IsPerpendicular(face.Normal, direction, options.PerpendicularToleranceDegrees)) continue;

            var score = Math.Abs(face.Normal.X * direction.X + face.Normal.Y * direction.Y);
            if (score <= bestScore) continue;

            best = face.Reference;
            bestScore = score;
        }

        return best;
    }

    private static Reference? ResolveByPlane(
        DimensionChainPoint tick,
        DimensionReferenceSet references,
        PlanPoint direction,
        DimensionChainOptions options)
    {
        Reference? best = null;
        var bestDistance = double.PositiveInfinity;
        foreach (var face in references.Faces)
        {
            if (!IsPerpendicular(face.Normal, direction, options.PerpendicularToleranceDegrees)) continue;

            var offsetAlong = (face.Segment.Start.X - tick.GeometryPoint.X) * direction.X +
                              (face.Segment.Start.Y - tick.GeometryPoint.Y) * direction.Y;
            if (Math.Abs(offsetAlong) > VertexSnapToleranceFeet) continue;

            var distance = face.Segment.DistanceTo(tick.GeometryPoint);
            if (distance > MaxReferenceDistanceFeet || distance >= bestDistance) continue;

            best = face.Reference;
            bestDistance = distance;
        }

        return best;
    }

    private static bool IsPerpendicular(PlanPoint normal, PlanPoint direction, double toleranceDegrees)
    {
        var dot = Math.Abs(normal.X * direction.X + normal.Y * direction.Y);
        return dot >= Math.Cos(Math.Max(0.0, Math.Min(90.0, toleranceDegrees)) * Math.PI / 180.0);
    }

    private static PlanPoint Normalize(PlanPoint vector)
    {
        var length = Math.Sqrt(vector.X * vector.X + vector.Y * vector.Y);
        if (length <= 1e-12) return new PlanPoint(0.0, 0.0);
        return new PlanPoint(vector.X / length, vector.Y / length);
    }
}
