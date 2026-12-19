using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.LinkedElementFinder.Core.Geometry;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LinkedElementFinder.Services;

/// <summary>
///     Measures an element's axis-aligned box in its own document's coordinates. Revit's own
///     <c>get_BoundingBox</c> is the first choice; geometry solids, the location point and the location
///     curve cover the elements whose built-in box is missing (linked rooms, MEP points, model lines).
/// </summary>
public sealed class ElementBoundsExtractor
{
    /// <summary>The half-size of the box built around a point-based element: 0.5 ft (≈152 mm).</summary>
    private const double PointHalfSize = 0.5;

    private readonly ILogger<ElementBoundsExtractor> _logger;

    /// <summary>Creates the extractor.</summary>
    public ElementBoundsExtractor(ILogger<ElementBoundsExtractor> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Returns the element's box in its document's coordinates, or <see cref="Bounds3.Empty" /> when
    ///     the element has no measurable geometry at all.
    /// </summary>
    public Bounds3 Extract(Element element)
    {
        var box = FromBuiltInBox(element);
        if (!box.IsEmpty && box.IsValid) return box;

        var solidBox = FromGeometry(element);
        if (!solidBox.IsEmpty) return solidBox;

        var locationBox = FromLocation(element);
        if (!locationBox.IsEmpty) return locationBox;

        // A flat built-in box (a room at floor level) is better than nothing: the caller pads it and
        // enforces the minimum extent, so the view still opens at the right place.
        return box.IsEmpty ? solidBox : box;
    }

    private Bounds3 FromBuiltInBox(Element element)
    {
        try
        {
            var box = element.get_BoundingBox(null);
            return box is null ? Bounds3.Empty : FromRevitBox(box);
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "LinkedElementFinder: get_BoundingBox не прочитан для элемента {ElementId}.", element.Id.ToLong());
            return Bounds3.Empty;
        }
    }

    private Bounds3 FromGeometry(Element element)
    {
        GeometryElement? geometry;
        try
        {
            var options = new Options
            {
                ComputeReferences = false,
                IncludeNonVisibleObjects = false,
                DetailLevel = ViewDetailLevel.Fine
            };

            geometry = element.get_Geometry(options);
            if (geometry is null) return Bounds3.Empty;

            var points = new List<XYZ>();
            CollectSolidPoints(geometry, points);
            return points.Count == 0 ? Bounds3.Empty : FromPoints(points);
        }
        catch (Exception exception)
        {
            // Exotic geometry (invalid solids, a face that cannot be triangulated) must degrade the row
            // to «Найден без геометрии», not fail the whole search run.
            _logger.LogDebug(exception, "LinkedElementFinder: геометрия не прочитана для элемента {ElementId}.", element.Id.ToLong());
            return Bounds3.Empty;
        }
    }

    private static void CollectSolidPoints(GeometryElement? geometry, ICollection<XYZ> points)
    {
        if (geometry is null) return;

        foreach (var geometryObject in geometry)
        {
            switch (geometryObject)
            {
                case Solid solid:
                    CollectSolidPoints(solid, points);
                    break;
                case GeometryInstance instance:
                    // GetInstanceGeometry returns the geometry already moved into the document's
                    // coordinate system, so the instance transform must not be applied twice.
                    CollectSolidPoints(instance.GetInstanceGeometry(), points);
                    break;
            }
        }
    }

    private static void CollectSolidPoints(Solid solid, ICollection<XYZ> points)
    {
        if (solid.Faces.Size == 0) return;

        foreach (Face face in solid.Faces)
        {
            var mesh = face.Triangulate();
            if (mesh is null) continue;

            foreach (var vertex in mesh.Vertices) points.Add(vertex);
        }
    }

    private static Bounds3 FromLocation(Element element)
    {
        try
        {
            switch (element.Location)
            {
                case LocationPoint { Point: { } point }:
                    var half = new XYZ(PointHalfSize, PointHalfSize, PointHalfSize);
                    return FromRevitBox(new BoundingBoxXYZ { Min = point - half, Max = point + half });

                case LocationCurve { Curve: { } curve }:
                    return FromPoints(curve.Tessellate());
            }
        }
        catch
        {
            // A location that cannot be read is treated as "no geometry": the row reports it.
        }

        return Bounds3.Empty;
    }

    private static Bounds3 FromPoints(IEnumerable<XYZ> points)
    {
        var box = Bounds3.Empty;
        foreach (var point in points)
        {
            var value = LinkedElementLocator.ToPoint3(point);
            box = box.Union(new Bounds3(value, value));
        }

        return box;
    }

    private static Bounds3 FromRevitBox(BoundingBoxXYZ box) =>
        new(LinkedElementLocator.ToPoint3(box.Min), LinkedElementLocator.ToPoint3(box.Max));
}
