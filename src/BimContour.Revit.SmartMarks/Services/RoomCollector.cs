using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.SmartMarks.Core.Geometry;
using BimContour.Revit.SmartMarks.Core.Model;
using BimContour.Revit.SmartMarks.Models;

namespace BimContour.Revit.SmartMarks.Services;

/// <summary>
///     Reads the placed rooms visible on the plan and converts their boundaries to the core room shapes.
///     The outer loop is the largest one; the rest become holes (columns and shafts).
/// </summary>
public sealed class RoomCollector
{
    private static readonly string[] ApartmentParameterNames =
    {
        "Номер квартиры",
        "Номер апартамента",
        "Квартира",
        "Apartment Number"
    };

    private const double PointToleranceMm = 0.01;

    /// <summary>Collects the placed, visible rooms of the view.</summary>
    public IReadOnlyList<RoomSnapshot> Collect(Document document, View view)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (view is null) throw new ArgumentNullException(nameof(view));

        var rooms = new FilteredElementCollector(document, view.Id)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .Cast<Room>();

        var result = new List<RoomSnapshot>();
        foreach (var room in rooms)
        {
            try
            {
                if (room.Area <= 0.0) continue;
                if (room.IsHidden(view)) continue;
                if (IsCategoryHidden(view, room)) continue;
                if (IsWorksetHidden(view, room)) continue;

                var shape = BuildShape(room);
                if (shape is null) continue;

                var elevation = room.Level?.Elevation ?? 0.0;
                result.Add(new RoomSnapshot(room, shape, elevation));
            }
            catch (Exception)
            {
                // A room with unreadable boundaries is skipped; the remaining rooms still get tags.
            }
        }

        return result;
    }

    private static RoomShape? BuildShape(Room room)
    {
        var options = new SpatialElementBoundaryOptions
        {
            SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Finish
        };

        var loops = room.GetBoundarySegments(options);
        if (loops is null || loops.Count == 0) return null;

        var polygons = new List<PlanPolygon>(loops.Count);
        foreach (var loop in loops)
        {
            if (!IsClosed(loop)) continue;
            var points = ToPlanPoints(loop);
            if (points.Count < 3) continue;
            try
            {
                polygons.Add(new PlanPolygon(points));
            }
            catch (ArgumentException)
            {
                // A degenerate loop cannot be a room boundary; the remaining loops still describe the room.
            }
        }

        if (polygons.Count == 0) return null;

        var outerIndex = 0;
        var outerArea = -1.0;
        for (var index = 0; index < polygons.Count; index++)
        {
            if (polygons[index].Area <= outerArea) continue;
            outerArea = polygons[index].Area;
            outerIndex = index;
        }

        var holes = new List<PlanPolygon>(polygons.Count - 1);
        for (var index = 0; index < polygons.Count; index++)
        {
            if (index == outerIndex) continue;
            holes.Add(polygons[index]);
        }

        var outer = polygons[outerIndex];
        var anchor = room.Location is LocationPoint locationPoint
            ? RevitUnits.ToMillimeters(locationPoint.Point)
            : outer.Centroid;

        return new RoomShape(
            room.UniqueId,
            RevitUnits.ToLong(room.Id),
            room.Number ?? string.Empty,
            room.Name ?? string.Empty,
            outer,
            holes,
            anchor,
            ResolveApartmentKey(room));
    }

    /// <summary>
    ///     True when the loop's last segment ends where the first one starts. A room from a link can
    ///     return an open loop; closing it implicitly would cut a diagonal across the room and place
    ///     tags outside the real body, so such a room is skipped and reported by the run summary.
    /// </summary>
    private static bool IsClosed(IList<BoundarySegment> loop)
    {
        if (loop.Count == 0) return false;

        var first = loop[0].GetCurve()?.GetEndPoint(0);
        var last = loop[loop.Count - 1].GetCurve()?.GetEndPoint(1);
        if (first is null || last is null) return false;

        return RevitUnits.ToMillimeters(first.DistanceTo(last)) <= 10.0;
    }

    private static List<PlanPoint> ToPlanPoints(IList<BoundarySegment> loop)
    {
        var points = new List<PlanPoint>();
        foreach (var segment in loop)
        {
            var curve = segment.GetCurve();
            if (curve is null) continue;

            foreach (var point in curve.Tessellate())
            {
                var planPoint = RevitUnits.ToMillimeters(point);
                if (points.Count > 0 &&
                    points[points.Count - 1].IsCloseTo(planPoint, PointToleranceMm))
                    continue;

                points.Add(planPoint);
            }
        }

        while (points.Count > 1 && points[0].IsCloseTo(points[points.Count - 1], PointToleranceMm))
            points.RemoveAt(points.Count - 1);

        return points;
    }

    private static string? ResolveApartmentKey(Room room)
    {
        foreach (var parameterName in ApartmentParameterNames)
        {
            var parameter = room.LookupParameter(parameterName);
            var value = parameter?.AsString();
            if (string.IsNullOrWhiteSpace(value)) value = parameter?.AsValueString();
            if (!string.IsNullOrWhiteSpace(value)) return value!.Trim();
        }

        return null;
    }

    private static bool IsCategoryHidden(View view, Element element)
    {
        var category = element.Category;
        if (category is null) return true;

        try
        {
            return view.GetCategoryHidden(category.Id);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool IsWorksetHidden(View view, Element element)
    {
        var worksetId = element.WorksetId;
        if (worksetId == WorksetId.InvalidWorksetId) return false;

        try
        {
            return view.GetWorksetVisibility(worksetId) == WorksetVisibility.Hidden;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
