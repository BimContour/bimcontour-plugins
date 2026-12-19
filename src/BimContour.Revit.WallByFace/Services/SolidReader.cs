using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Reads the geometry the engine works with: the solid bodies of an element in world coordinates
///     and the solid bodies of the temporary mass basis.
/// </summary>
internal static class SolidReader
{
    /// <summary>
    ///     Collects the solid bodies of an element, unwrapping family instances. Solids without faces
    ///     (open shells) and zero-volume bodies are dropped: Wall by Face cannot use them.
    /// </summary>
    public static IReadOnlyList<Solid> ReadElementSolids(Element element)
    {
        var solids = new List<Solid>();
        var options = new Options
        {
            DetailLevel = ViewDetailLevel.Fine,
            ComputeReferences = true
        };

        Collect(element.get_Geometry(options), solids, 0);
        return solids;
    }

    /// <summary>Collects the solid bodies of a geometry element, unwrapping nested geometry instances.</summary>
    public static IReadOnlyList<Solid> ReadSolids(GeometryElement? geometry)
    {
        var solids = new List<Solid>();
        Collect(geometry, solids, 0);
        return solids;
    }

    private static void Collect(GeometryElement? geometry, List<Solid> solids, int depth)
    {
        // Guard against pathological recursion in exotic family geometry.
        if (geometry is null || depth > 6) return;

        foreach (var geometryObject in geometry)
        {
            switch (geometryObject)
            {
                case Solid solid when solid.Faces.Size > 0 && solid.Volume > 1e-9:
                    solids.Add(solid);
                    break;
                case GeometryInstance instance:
                    Collect(instance.GetInstanceGeometry(), solids, depth + 1);
                    break;
            }
        }
    }

    /// <summary>
    ///     Reads the world bounds of a solid from its face edges. <see cref="Solid.GetBoundingBox" /> is
    ///     not usable here: for the geometry of a family instance it returns the box in the element's
    ///     own untransformed frame (a relocated or rotated family instance reports a box around the
    ///     origin), while the face edges are always in world coordinates. Same-type instances therefore
    ///     share the instance-frame box and a bounds match by it cannot tell which source element a mass
    ///     solid belongs to.
    /// </summary>
    /// <returns>The world bounds, or <see langword="null" /> when the solid has no readable edges.</returns>
    public static BoundingBoxXYZ? ReadWorldBounds(Solid solid)
    {
        var min = new XYZ(double.MaxValue, double.MaxValue, double.MaxValue);
        var max = new XYZ(double.MinValue, double.MinValue, double.MinValue);
        var found = false;

        try
        {
            foreach (Face face in solid.Faces)
            {
                foreach (CurveLoop loop in face.GetEdgesAsCurveLoops())
                {
                    foreach (Curve curve in loop)
                    {
                        foreach (var point in curve.Tessellate())
                        {
                            found = true;
                            min = new XYZ(
                                Math.Min(min.X, point.X),
                                Math.Min(min.Y, point.Y),
                                Math.Min(min.Z, point.Z));
                            max = new XYZ(
                                Math.Max(max.X, point.X),
                                Math.Max(max.Y, point.Y),
                                Math.Max(max.Z, point.Z));
                        }
                    }
                }
            }
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            return null;
        }

        return found ? new BoundingBoxXYZ { Min = min, Max = max } : null;
    }

    /// <summary>
    ///     Matches the solids of the mass basis to the source elements by their world bounds. Every
    ///     solid of the mass basis was created from exactly one source solid, so the bounds coincide
    ///     up to the floating point noise of the round trip through the family document. Both sides use
    ///     <see cref="ReadWorldBounds" />: the instance-frame box of <see cref="Solid.GetBoundingBox" />
    ///     is the same for all instances of a type and would send the walls of a whole run to the first
    ///     element.
    /// </summary>
    public static Dictionary<long, List<Face>> MapMassFacesToElements(
        IReadOnlyList<Solid> massSolids,
        IReadOnlyList<SourceElementInfo> sources,
        double tolerance)
    {
        var map = new Dictionary<long, List<Face>>();
        var used = new HashSet<long>();

        foreach (var massSolid in massSolids)
        {
            var bounds = ReadWorldBounds(massSolid);
            if (bounds is null) continue;

            foreach (var source in sources)
            {
                if (used.Contains(source.ElementId)) continue;

                if (!BoundsMatchAny(source.SolidBounds, bounds, tolerance)) continue;

                used.Add(source.ElementId);
                if (!map.TryGetValue(source.ElementId, out var faces))
                {
                    faces = new List<Face>();
                    map[source.ElementId] = faces;
                }

                foreach (Face face in massSolid.Faces) faces.Add(face);
                break;
            }
        }

        return map;
    }

    private static bool BoundsMatchAny(IReadOnlyList<BoundingBoxXYZ> sourceBounds, BoundingBoxXYZ massBounds, double tolerance)
    {
        foreach (var bounds in sourceBounds)
        {
            if (BoundsMatch(bounds, massBounds, tolerance)) return true;
        }

        return false;
    }

    private static bool BoundsMatch(BoundingBoxXYZ first, BoundingBoxXYZ second, double tolerance) =>
        Math.Abs(first.Min.X - second.Min.X) <= tolerance
        && Math.Abs(first.Min.Y - second.Min.Y) <= tolerance
        && Math.Abs(first.Min.Z - second.Min.Z) <= tolerance
        && Math.Abs(first.Max.X - second.Max.X) <= tolerance
        && Math.Abs(first.Max.Y - second.Max.Y) <= tolerance
        && Math.Abs(first.Max.Z - second.Max.Z) <= tolerance;
}
