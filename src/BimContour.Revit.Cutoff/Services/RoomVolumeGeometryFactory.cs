using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.Cutoff.Core.Planning;

namespace BimContour.Revit.Cutoff.Services;

/// <summary>
///     Геометрия 3D-объёма помещения: четыре стратегии строго по приоритету — выдавливание контура
///     выдавливания по тесселированным петлям, по точным дугам/линиям, по каждой петле отдельно и,
///     наконец, копия геометрии помещения через <see cref="SpatialElementGeometryCalculator" />.
///     Логика включает
///     допуски 0.1/50 мм и обёртку-пересечение для отвязки BRep от помещения.
/// </summary>
internal static class RoomVolumeGeometryFactory
{
    private const double MillimetresPerFoot = RoomHeightLimits.MillimetresPerFoot;
    private const double VertexToleranceFeet =
        RoomVolumeRules.BoundaryVertexToleranceMm / MillimetresPerFoot;
    private const double ClosingToleranceFeet =
        RoomVolumeRules.BoundaryClosingToleranceMm / MillimetresPerFoot;
    private const double SolidVolumeEpsilon = RoomHeightLimits.SolidVolumeEpsilon;

    /// <summary>Результат подбора геометрии для одного помещения.</summary>
    internal sealed class Candidate
    {
        public Candidate(Room room)
        {
            Room = room;
        }

        public Room Room { get; }

        /// <summary>Метка сработавшей стратегии (<c>boundary_extrusion</c> и т. п.).</summary>
        public string? Method { get; set; }

        /// <summary>Геометрия объёма; <see langword="null" /> — ни одна стратегия не сработала.</summary>
        public List<GeometryObject>? Geometry { get; set; }

        /// <summary>Ошибки всех стратегий через «; ».</summary>
        public string? Error { get; set; }
    }

    /// <summary>Подбирает геометрию объёма помещения, пробуя стратегии по приоритету.</summary>
    public static Candidate AnalyzeOne(Document document, Room room)
    {
        var candidate = new Candidate(room);

        try
        {
            var box = RequireBox(room);
            var loops = BoundaryLoops(room, box.Min.Z);
            var solid = GeometryCreationUtilities.CreateExtrusionGeometry(
                loops, XYZ.BasisZ, box.Max.Z - box.Min.Z);
            candidate.Method = "boundary_extrusion";
            candidate.Geometry = new List<GeometryObject> { solid };
            return candidate;
        }
        catch (Exception error)
        {
            candidate.Error = "boundary_extrusion: " + error.Message;
        }

        try
        {
            var box = RequireBox(room);
            var loops = ExactBoundaryLoops(room, box.Min.Z);
            var solid = GeometryCreationUtilities.CreateExtrusionGeometry(
                loops, XYZ.BasisZ, box.Max.Z - box.Min.Z);
            candidate.Method = "exact_boundary_extrusion";
            candidate.Geometry = new List<GeometryObject> { solid };
            candidate.Error = null;
            return candidate;
        }
        catch (Exception error)
        {
            candidate.Error += "; exact_boundary_extrusion: " + error.Message;
        }

        try
        {
            var box = RequireBox(room);
            var loops = BoundaryLoops(room, box.Min.Z);
            var pieces = loops
                .Select(loop => (GeometryObject)GeometryCreationUtilities.CreateExtrusionGeometry(
                    new List<CurveLoop> { loop }, XYZ.BasisZ, box.Max.Z - box.Min.Z))
                .ToList();
            if (pieces.Count == 0) throw new InvalidOperationException("No independently valid boundary loops");
            candidate.Method = "loopwise_extrusion_" + pieces.Count;
            candidate.Geometry = pieces;
            candidate.Error = null;
            return candidate;
        }
        catch (Exception error)
        {
            candidate.Error += "; loopwise_extrusion: " + error.Message;
        }

        try
        {
            var calculator = new SpatialElementGeometryCalculator(document);
            var geometry = calculator.CalculateSpatialElementGeometry(room).GetGeometry();
            if (geometry is null || geometry.Volume <= SolidVolumeEpsilon)
                throw new InvalidOperationException("Spatial room geometry is empty");

            // Солиды пространственной геометрии несут ссылки на помещение, и DirectShape не примет
            // их как есть. Пересечение с охватывающим временным боксом даёт независимый BRep того же
            // объёма.
            var roomBox = RequireBox(room);
            const double margin = 1.0;
            var z0 = roomBox.Min.Z - margin;
            var corners = new List<XYZ>
            {
                new XYZ(roomBox.Min.X - margin, roomBox.Min.Y - margin, z0),
                new XYZ(roomBox.Max.X + margin, roomBox.Min.Y - margin, z0),
                new XYZ(roomBox.Max.X + margin, roomBox.Max.Y + margin, z0),
                new XYZ(roomBox.Min.X - margin, roomBox.Max.Y + margin, z0)
            };
            var boxLoop = new CurveLoop();
            for (var index = 0; index < 4; index++)
                boxLoop.Append(Line.CreateBound(corners[index], corners[(index + 1) % 4]));

            var enclosing = GeometryCreationUtilities.CreateExtrusionGeometry(
                new List<CurveLoop> { boxLoop },
                XYZ.BasisZ,
                roomBox.Max.Z - roomBox.Min.Z + 2 * margin);
            var detached = BooleanOperationsUtils.ExecuteBooleanOperation(
                geometry, enclosing, BooleanOperationsType.Intersect);
            if (detached is null || detached.Volume <= SolidVolumeEpsilon)
                throw new InvalidOperationException("Detached room geometry is empty");

            candidate.Method = "spatial_element_boolean_copy";
            candidate.Geometry = new List<GeometryObject> { detached };
            candidate.Error = null;
            return candidate;
        }
        catch (Exception error)
        {
            candidate.Error += "; spatial_element_geometry: " + error.Message;
        }

        return candidate;
    }

    /// <summary>Рекурсивно обходит геометрию и отдаёт солиды с ненулевым объёмом.</summary>
    public static IEnumerable<Solid> Solids(GeometryElement? geometry)
    {
        if (geometry is null) yield break;

        foreach (var item in geometry)
        {
            if (item is Solid solid && solid.Volume > SolidVolumeEpsilon)
            {
                yield return solid;
                continue;
            }

            if (item is GeometryInstance instance)
            {
                foreach (var nested in Solids(instance.GetInstanceGeometry())) yield return nested;
            }
        }
    }

    /// <summary>Рекурсивно обходит геометрию и отдаёт меши (пространственная геометрия — поверхность).</summary>
    public static IEnumerable<Mesh> Meshes(GeometryElement? geometry)
    {
        if (geometry is null) yield break;

        foreach (var item in geometry)
        {
            if (item is Mesh mesh)
            {
                yield return mesh;
                continue;
            }

            if (item is GeometryInstance instance)
            {
                foreach (var nested in Meshes(instance.GetInstanceGeometry())) yield return nested;
            }
        }
    }

    private static BoundingBoxXYZ RequireBox(Room room)
    {
        var box = room.get_BoundingBox(null);
        if (box is null || box.Max.Z - box.Min.Z <= 1e-6)
            throw new InvalidOperationException("Room has no valid height");
        return box;
    }

    /// <summary>Плоская кривая на высоте <paramref name="z" />; сложные кривые возвращают null.</summary>
    private static Curve? Flatten(Curve curve, double z)
    {
        if (curve is Line line)
        {
            var start = line.GetEndPoint(0);
            var end = line.GetEndPoint(1);
            return Line.CreateBound(new XYZ(start.X, start.Y, z), new XYZ(end.X, end.Y, z));
        }

        if (curve is Arc arc)
        {
            var start = arc.GetEndPoint(0);
            var end = arc.GetEndPoint(1);
            var middle = arc.Evaluate(0.5, true);
            return Arc.Create(
                new XYZ(start.X, start.Y, z),
                new XYZ(end.X, end.Y, z),
                new XYZ(middle.X, middle.Y, z));
        }

        var points = curve.Tessellate();
        if (points.Count < 2) throw new InvalidOperationException("Boundary curve cannot be tessellated");
        return null;
    }

    /// <summary>Петли контура помещения по хордам: тесселяция сегментов на фактическом низу.</summary>
    private static List<CurveLoop> BoundaryLoops(Room room, double z)
    {
        var boundaries = ReadBoundaries(room);
        var loops = new List<CurveLoop>();
        foreach (var boundary in boundaries)
        {
            var vertices = new List<XYZ>();
            foreach (var segment in boundary)
            {
                var source = segment.GetCurve();
                var points = source.Tessellate().Select(point => new XYZ(point.X, point.Y, z)).ToList();
                if (points.Count < 2) continue;

                if (vertices.Count == 0)
                {
                    vertices.AddRange(points);
                }
                else
                {
                    if (vertices[vertices.Count - 1].DistanceTo(points[points.Count - 1])
                        < vertices[vertices.Count - 1].DistanceTo(points[0]))
                    {
                        points.Reverse();
                    }

                    for (var index = 1; index < points.Count; index++)
                    {
                        if (vertices[vertices.Count - 1].DistanceTo(points[index]) > VertexToleranceFeet)
                            vertices.Add(points[index]);
                    }
                }
            }

            if (vertices.Count < 3) throw new InvalidOperationException("Boundary loop has fewer than three vertices");

            if (vertices[vertices.Count - 1].DistanceTo(vertices[0]) <= ClosingToleranceFeet)
                vertices[vertices.Count - 1] = vertices[0];
            else
                vertices.Add(vertices[0]);

            var curves = new List<Curve>();
            for (var index = 1; index < vertices.Count; index++)
            {
                if (vertices[index - 1].DistanceTo(vertices[index]) > VertexToleranceFeet)
                    curves.Add(Line.CreateBound(vertices[index - 1], vertices[index]));
            }

            loops.Add(CurveLoop.Create(curves));
        }

        return loops;
    }

    /// <summary>Петли контура помещения с точными линиями и дугами (без тесселяции).</summary>
    private static List<CurveLoop> ExactBoundaryLoops(Room room, double z)
    {
        var boundaries = ReadBoundaries(room);
        var loops = new List<CurveLoop>();
        foreach (var boundary in boundaries)
        {
            var curves = new List<Curve>();
            XYZ? previous = null;
            foreach (var segment in boundary)
            {
                var source = segment.GetCurve();
                var flattened = Flatten(source, z);
                var pieces = new List<Curve>();
                if (flattened is not null)
                {
                    pieces.Add(flattened);
                }
                else
                {
                    var points = source.Tessellate().Select(point => new XYZ(point.X, point.Y, z)).ToList();
                    for (var index = 1; index < points.Count; index++)
                    {
                        if (points[index - 1].DistanceTo(points[index]) > VertexToleranceFeet)
                            pieces.Add(Line.CreateBound(points[index - 1], points[index]));
                    }
                }

                foreach (var original in pieces)
                {
                    var piece = original;
                    if (previous is not null
                        && previous.DistanceTo(piece.GetEndPoint(1)) < previous.DistanceTo(piece.GetEndPoint(0)))
                    {
                        piece = piece.CreateReversed();
                    }

                    curves.Add(piece);
                    previous = piece.GetEndPoint(1);
                }
            }

            if (curves.Count < 3) throw new InvalidOperationException("Boundary loop has fewer than three curves");
            loops.Add(CurveLoop.Create(curves));
        }

        return loops;
    }

    private static IList<IList<BoundarySegment>> ReadBoundaries(Room room)
    {
        IList<IList<BoundarySegment>>? boundaries;
        try
        {
            using var options = new SpatialElementBoundaryOptions();
            boundaries = room.GetBoundarySegments(options);
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException("Room boundary loops are not readable: " + exception.Message);
        }

        if (boundaries is null || boundaries.Count == 0)
            throw new InvalidOperationException("Room has no boundary loops");
        return boundaries;
    }
}
