using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Services;

/// <summary>
///     Collects the dimension reference candidates: vertical side faces of the floor solids (with
///     their plan segment and face reference) and the straight grid axes visible on the plan. A
///     floor with unreadable geometry is skipped; the rest still produce references.
/// </summary>
public sealed class DimensionReferenceCollector
{
    /// <summary>Collects the face and axis references for the given floors and view.</summary>
    public DimensionReferenceSet Collect(Document document, IReadOnlyList<Floor> floors, ViewPlan view)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (floors is null) throw new ArgumentNullException(nameof(floors));
        if (view is null) throw new ArgumentNullException(nameof(view));

        var faces = new List<DimensionFaceReference>();
        foreach (var floor in floors)
        {
            try
            {
                CollectFloorFaces(floor, faces);
            }
            catch (Exception)
            {
                // A floor whose solids cannot be read is left out of the reference pool.
            }
        }

        return new DimensionReferenceSet(faces, CollectAxes(document, view));
    }

    private static void CollectFloorFaces(Floor floor, List<DimensionFaceReference> faces)
    {
        var geometry = floor.get_Geometry(new Options
        {
            ComputeReferences = true,
            DetailLevel = ViewDetailLevel.Fine,
            IncludeNonVisibleObjects = false
        });
        if (geometry is null) return;

        var ownerId = floor.Id.ToLong();
        foreach (var geometryObject in geometry)
        {
            if (geometryObject is not Solid solid) continue;

            foreach (Face face in solid.Faces)
            {
                try
                {
                    var reference = face.Reference;
                    if (reference is null) continue;

                    var normal = face.ComputeNormal(UV.Zero);
                    if (Math.Abs(normal.Z) > 0.01) continue;

                    var planNormal = new PlanPoint(normal.X, normal.Y);
                    var normalLength = Math.Sqrt(planNormal.X * planNormal.X + planNormal.Y * planNormal.Y);
                    if (normalLength <= 1e-9) continue;

                    var points = ReadFacePlanPoints(face);
                    if (points.Count < 2) continue;

                    var (first, second) = FarthestPair(points);
                    var segment = new PlanSegment(first, second);
                    if (segment.Length < 1e-3) continue;

                    faces.Add(new DimensionFaceReference(
                        ownerId,
                        segment,
                        new PlanPoint(planNormal.X / normalLength, planNormal.Y / normalLength),
                        reference));
                }
                catch (Exception)
                {
                    // A face with unreadable geometry is not a reference candidate.
                }
            }
        }
    }

    private static List<PlanPoint> ReadFacePlanPoints(Face face)
    {
        var points = new List<PlanPoint>();
        try
        {
            foreach (var loop in face.GetEdgesAsCurveLoops())
            {
                foreach (var curve in loop)
                {
                    foreach (var point in curve.Tessellate())
                    {
                        var planPoint = new PlanPoint(point.X, point.Y);
                        if (points.Count > 0 && points[points.Count - 1].IsCloseTo(planPoint, 1e-9)) continue;
                        points.Add(planPoint);
                    }
                }
            }
        }
        catch (Exception)
        {
            // A face without edge loops falls back to its mesh below.
        }

        if (points.Count >= 2) return points;

        var mesh = face.Triangulate();
        for (var index = 0; index < mesh.NumTriangles; index++)
        {
            var triangle = mesh.get_Triangle(index);
            for (var vertex = 0; vertex < 3; vertex++)
            {
                var point = triangle.get_Vertex(vertex);
                points.Add(new PlanPoint(point.X, point.Y));
            }
        }

        return points;
    }

    private static (PlanPoint First, PlanPoint Second) FarthestPair(IReadOnlyList<PlanPoint> points)
    {
        var first = points[0];
        var second = points[1];
        var bestDistance = -1.0;
        for (var left = 0; left < points.Count; left++)
        {
            for (var right = left + 1; right < points.Count; right++)
            {
                var distance = points[left].DistanceTo(points[right]);
                if (distance <= bestDistance) continue;

                bestDistance = distance;
                first = points[left];
                second = points[right];
            }
        }

        return (first, second);
    }

    private static List<DimensionAxisReference> CollectAxes(Document document, ViewPlan view)
    {
        var axes = new List<DimensionAxisReference>();
        var grids = document.CollectElements(view.Id)
            .OfClass<Grid>()
            .ToElements()
            .Cast<Grid>();
        foreach (var grid in grids)
        {
            try
            {
                var curves = grid.GetCurvesInView(DatumExtentType.ViewSpecific, view);
                if (curves is null || curves.Count == 0 || curves[0] is not Line line) continue;

                var start = line.GetEndPoint(0);
                var end = line.GetEndPoint(1);
                if (!IsAxisAligned(start, end)) continue;

                axes.Add(new DimensionAxisReference(
                    new PlanSegment(new PlanPoint(start.X, start.Y), new PlanPoint(end.X, end.Y)),
                    grid));
            }
            catch (Exception)
            {
                // A grid without a readable view curve is not an anchor candidate.
            }
        }

        return axes;
    }

    private static bool IsAxisAligned(XYZ start, XYZ end)
    {
        var deltaX = Math.Abs(end.X - start.X);
        var deltaY = Math.Abs(end.Y - start.Y);
        var length = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
        if (length <= 1e-9) return false;

        var tolerance = length * Math.Sin(2.0 * Math.PI / 180.0);
        return deltaX <= tolerance || deltaY <= tolerance;
    }
}
