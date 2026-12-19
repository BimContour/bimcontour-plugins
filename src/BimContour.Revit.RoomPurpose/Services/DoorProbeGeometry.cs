using Autodesk.Revit.DB;

namespace BimContour.Revit.RoomPurpose.Services;

/// <summary>
///     The two sides of a door to look for a room on: a base point on the door, the horizontal normal of
///     the door's wall and the offsets tried on both sides of the wall. The offsets start just outside the
///     host wall and step further away, so the first room met on a side is the adjacent one even when the
///     linked wall is thicker than the host one.
/// </summary>
internal sealed class DoorProbeGeometry
{
    /// <summary>The margin from the host wall face: the probe must start outside the host wall.</summary>
    private static readonly double Margin = 0.1.FromMeters();

    /// <summary>The steps from the wall face, tried in order until a room is found.</summary>
    private static readonly double[] Steps = { 0.0, 0.15.FromMeters(), 0.3.FromMeters(), 0.5.FromMeters(), 0.8.FromMeters() };

    private readonly double[] _offsets;

    private DoorProbeGeometry(XYZ basePoint, XYZ normal, double wallHalfWidth)
    {
        BasePoint = basePoint;
        Normal = normal;

        _offsets = new double[Steps.Length];
        for (var index = 0; index < Steps.Length; index++)
            _offsets[index] = wallHalfWidth + Margin + Steps[index];
    }

    /// <summary>The base point at the door's mid height: every probe point keeps this height.</summary>
    public XYZ BasePoint { get; }

    /// <summary>The horizontal unit normal of the door's wall: the direction ×1 and ×−1 are the two sides.</summary>
    public XYZ Normal { get; }

    /// <summary>The distances tried on each side, nearest to the wall first.</summary>
    public IReadOnlyList<double> Offsets => _offsets;

    /// <summary>
    ///     The probe of the element, or <see langword="null" /> when neither a point on the door nor the
    ///     wall orientation can be read: such an element keeps only its own document's rooms.
    /// </summary>
    public static DoorProbeGeometry? TryCreate(FamilyInstance element)
    {
        var box = TryReadBoundingBox(element);
        var boxCenter = ReadBoxCenter(box);
        var basePoint = TryReadLocationPoint(element) ?? boxCenter;
        if (basePoint is null) return null;

        var normal = TryReadNormal(element);
        if (normal is null) return null;

        // The room lookup is a 3D containment: the probe must be well inside the room's height, not at
        // the floor level where the door's base point sits.
        var height = boxCenter is null ? basePoint.Z + 1.0.FromMeters() : boxCenter.Z;

        return new DoorProbeGeometry(new XYZ(basePoint.X, basePoint.Y, height), normal, ReadHostWallHalfWidth(element));
    }

    /// <summary>The probe point on the given side (−1 or +1) at the given distance from the wall face.</summary>
    public XYZ PointAt(int side, double offset) =>
        new(
            BasePoint.X + Normal.X * side * offset,
            BasePoint.Y + Normal.Y * side * offset,
            BasePoint.Z);

    /// <summary>
    ///     The horizontal direction perpendicular to the wall: the host wall's line first (the wall knows
    ///     its orientation best), then the family's facing direction, then the hand direction — a door is
    ///     placed across the wall, so its hand runs along the wall.
    /// </summary>
    private static XYZ? TryReadNormal(FamilyInstance element)
    {
        var wallDirection = TryReadHostWallDirection(element);
        if (wallDirection is not null && Perpendicular(wallDirection) is { } wallNormal) return wallNormal;

        var facing = TryReadOrientation(() => element.FacingOrientation);
        if (Horizontal(facing) is { } facingNormal) return facingNormal;

        var hand = TryReadOrientation(() => element.HandOrientation);
        return hand is null ? null : Perpendicular(hand);
    }

    /// <summary>The horizontal unit vector perpendicular to the given direction.</summary>
    private static XYZ? Perpendicular(XYZ direction) => Horizontal(new XYZ(-direction.Y, direction.X, 0));

    /// <summary>The horizontal unit vector of the given direction, or null when it has no horizontal part.</summary>
    private static XYZ? Horizontal(XYZ? direction)
    {
        if (direction is null) return null;

        var horizontal = new XYZ(direction.X, direction.Y, 0);
        return horizontal.GetLength() < 1e-6 ? null : horizontal.Normalize();
    }

    /// <summary>
    ///     The world center of the element's box: the box min/max are in the box's own coordinate system,
    ///     so the box transform must be applied before the point is used as a model coordinate.
    /// </summary>
    private static XYZ? ReadBoxCenter(BoundingBoxXYZ? box)
    {
        if (box is null) return null;

        var localCenter = new XYZ(
            (box.Min.X + box.Max.X) / 2,
            (box.Min.Y + box.Max.Y) / 2,
            (box.Min.Z + box.Max.Z) / 2);

        return box.Transform.OfPoint(localCenter);
    }

    /// <summary>The host wall's plan direction, or null for a door with no straight host wall.</summary>
    private static XYZ? TryReadHostWallDirection(FamilyInstance element)
    {
        try
        {
            if (element.Host is not Wall wall) return null;
            if (wall.Location is not LocationCurve location) return null;

            var curve = location.Curve;
            if (curve is null) return null;

            // A curved wall is rare for a door: the chord of its curve is a good enough approximation of
            // the wall direction at the door.
            var direction = curve is Line line ? line.Direction : curve.GetEndPoint(1) - curve.GetEndPoint(0);
            return direction.GetLength() < 1e-9 ? null : direction;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>The host wall half width, or 0 for a door that is not hosted in a wall.</summary>
    private static double ReadHostWallHalfWidth(FamilyInstance element)
    {
        try
        {
            return element.Host is Wall wall ? Math.Abs(wall.Width) / 2 : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static BoundingBoxXYZ? TryReadBoundingBox(FamilyInstance element)
    {
        try
        {
            return element.get_BoundingBox(null);
        }
        catch
        {
            return null;
        }
    }

    private static XYZ? TryReadLocationPoint(FamilyInstance element)
    {
        try
        {
            return (element.Location as LocationPoint)?.Point;
        }
        catch
        {
            return null;
        }
    }

    private static XYZ? TryReadOrientation(Func<XYZ> read)
    {
        try
        {
            return read();
        }
        catch
        {
            return null;
        }
    }
}
