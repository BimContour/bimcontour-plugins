using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB.Architecture;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     The spatial half of the snapshot: the rooms an element lives in or borders, its position
///     relative to its level and the categories of the elements right next to it. The context is read
///     for the first instance of each type — that is the descriptor a type-level run sends — so the
///     per-element spatial cost stays out of the collection pass. Every read degrades to
///     <see langword="null" /> instead of failing the whole snapshot.
/// </summary>
public sealed partial class ElementSnapshotService
{
    /// <summary>
    ///     How far around an element the neighbour search looks: far enough to reach the wall or the
    ///     furniture next to it, close enough not to pull the whole floor into the prompt.
    /// </summary>
    private const double NeighbourRadiusMeters = 1.5;

    private const int MaxNeighbourCategories = 3;
    private const int MaxNeighbourCandidates = 400;

    /// <summary>How far off a wall face the room probe steps: it clears the wall's own thickness.</summary>
    private const double WallProbeOffsetMeters = 0.1;

    /// <summary>The vertical tolerance within which an element counts as standing on its level.</summary>
    private const double LevelHeightToleranceMeters = 0.01;

    private const double PointTolerance = 1e-6;

    /// <summary>
    ///     The rooms the element lives in or borders. A wall carries the rooms on both sides, a door or
    ///     window its explicit from/to rooms, and anything else the room containing its centre; a slab,
    ///     ceiling or roof has no room inside its own thickness, so the probes above and below the box
    ///     catch those rooms instead.
    /// </summary>
    private static string? ResolveRoomNames(Document document, Element element, BoundingBoxXYZ? box)
    {
        try
        {
            var names = new List<string>();

            switch (element)
            {
                case Wall wall:
                    CollectWallRoomNames(document, wall, box, names);
                    break;
                case FamilyInstance instance:
                    // A placed door or window knows its rooms explicitly; the properties throw for
                    // instances that are not room-bounding, so each read is guarded on its own.
                    AddRoomName(names, TryReadRoomName(() => instance.FromRoom));
                    AddRoomName(names, TryReadRoomName(() => instance.ToRoom));
                    AddRoomName(names, TryReadRoomName(() => instance.Room));
                    break;
            }

            AddRoomName(names, ReadRoomAt(document, CenterOf(box)));

            if (names.Count == 0 && box is not null)
            {
                var clearance = UnitUtils.ConvertToInternalUnits(WallProbeOffsetMeters, UnitTypeId.Meters);
                AddRoomName(names, ReadRoomAt(document, AboveBox(box, clearance)));
                AddRoomName(names, ReadRoomAt(document, BelowBox(box, clearance)));
            }

            return names.Count == 0 ? null : string.Join(" / ", names);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     The rooms on both faces of a wall: the wall's box sits inside the wall, where no room
    ///     contains it, so the probe steps off the wall axis by half its width plus a small clearance.
    /// </summary>
    private static void CollectWallRoomNames(
        Document document,
        Wall wall,
        BoundingBoxXYZ? box,
        List<string> names)
    {
        if (box is null) return;

        var curve = (wall.Location as LocationCurve)?.Curve;
        if (curve is null) return;

        var start = curve.GetEndPoint(0);
        var end = curve.GetEndPoint(1);
        var direction = end - start;
        if (direction.GetLength() < PointTolerance) return;

        var normal = new XYZ(-direction.Y, direction.X, 0).Normalize();
        var offset = wall.Width / 2 + UnitUtils.ConvertToInternalUnits(WallProbeOffsetMeters, UnitTypeId.Meters);
        var midpoint = (start + end) * 0.5;
        var probe = new XYZ(midpoint.X, midpoint.Y, (box.Min.Z + box.Max.Z) / 2);

        AddRoomName(names, ReadRoomAt(document, probe + normal * offset));
        AddRoomName(names, ReadRoomAt(document, probe - normal * offset));
    }

    /// <summary>
    ///     The element's bottom relative to its level: «+1.20 м над отметкой уровня» instead of an
    ///     absolute coordinate, which says nothing without the level's own elevation.
    /// </summary>
    private static string? FormatElevation(BoundingBoxXYZ? box, LevelInfo? level)
    {
        if (box is null || level is null) return null;

        try
        {
            var meters = (box.Min.Z - level.Elevation).ToMeters();
            if (Math.Abs(meters) < LevelHeightToleranceMeters) return "на отметке уровня";

            var text = meters.ToString("0.00", CultureInfo.InvariantCulture);
            return meters > 0
                ? "+" + text + " м над отметкой уровня"
                : text + " м ниже отметки уровня";
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     The categories of the elements within <see cref="NeighbourRadiusMeters" /> of the element:
    ///     the «next to what» half of the spatial context. Rooms are skipped — the room column already
    ///     names them — and so is the element's own category.
    /// </summary>
    private static string? ResolveNeighbours(Document document, Element element, BoundingBoxXYZ? box)
    {
        if (box is null) return null;

        try
        {
            var radius = UnitUtils.ConvertToInternalUnits(NeighbourRadiusMeters, UnitTypeId.Meters);
            var outline = new Outline(
                new XYZ(box.Min.X - radius, box.Min.Y - radius, box.Min.Z - radius),
                new XYZ(box.Max.X + radius, box.Max.Y + radius, box.Max.Z + radius));
            var roomCategory = BuiltInCategory.OST_Rooms.ToCategory(document);
            var ownCategory = element.Category?.Id;
            var names = new List<string>();
            var candidates = 0;

            var neighbours = new FilteredElementCollector(document)
                .WherePasses(new BoundingBoxIntersectsFilter(outline))
                .WhereElementIsNotElementType()
                .ToElements();

            foreach (var neighbour in neighbours)
            {
                if (++candidates > MaxNeighbourCandidates) break;
                if (neighbour.Id == element.Id) continue;

                var category = neighbour.Category;
                if (category is null) continue;
                if (ownCategory is not null && category.Id == ownCategory) continue;
                if (roomCategory is not null && category.Id == roomCategory.Id) continue;

                var name = category.Name;
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (names.Any(existing => string.Equals(existing, name, StringComparison.Ordinal))) continue;

                names.Add(name!);
                if (names.Count >= MaxNeighbourCategories) break;
            }

            return names.Count == 0 ? null : string.Join(", ", names);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? ReadRoomAt(Document document, XYZ? point)
    {
        if (point is null) return null;

        try
        {
            // GetRoomAtPoint looks the room up in the final phase, so a demolished or another-phase
            // room cannot be picked (the same contract the RoomPurpose module relies on).
            return document.GetRoomAtPoint(point)?.Name;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void AddRoomName(List<string> names, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        if (names.Any(existing => string.Equals(existing, name, StringComparison.Ordinal))) return;

        names.Add(name!);
    }

    /// <summary>The centre of the element's box, or <see langword="null" /> when there is no box.</summary>
    private static XYZ? CenterOf(BoundingBoxXYZ? box) =>
        box is null
            ? null
            : new XYZ(
                (box.Min.X + box.Max.X) / 2,
                (box.Min.Y + box.Max.Y) / 2,
                (box.Min.Z + box.Max.Z) / 2);

    private static XYZ AboveBox(BoundingBoxXYZ box, double clearance) =>
        new((box.Min.X + box.Max.X) / 2, (box.Min.Y + box.Max.Y) / 2, box.Max.Z + clearance);

    private static XYZ BelowBox(BoundingBoxXYZ box, double clearance) =>
        new((box.Min.X + box.Max.X) / 2, (box.Min.Y + box.Max.Y) / 2, box.Min.Z - clearance);

    private static T? TryRead<T>(Func<T?> read) where T : class
    {
        try
        {
            return read();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Reads the name of the room a property returns; a property that throws yields no room.</summary>
    private static string? TryReadRoomName(Func<Room?> roomOf)
    {
        try
        {
            return roomOf()?.Name;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
