namespace BimContour.Revit.CurtainWallRounding.Core.Planning;

/// <summary>One curtain wall as read from the document, before the rounding decision is made.</summary>
public sealed class CurtainWallLengthSample
{
    /// <summary>Creates a sample for one curtain wall.</summary>
    /// <param name="elementId">The Revit element id.</param>
    /// <param name="typeName">The curtain wall type name; <see langword="null" /> becomes an empty string.</param>
    /// <param name="levelName">The base level name; <see langword="null" /> becomes an empty string.</param>
    /// <param name="lengthMillimeters">The location curve length in millimetres.</param>
    /// <param name="isStraight">Whether the location curve is a straight line.</param>
    public CurtainWallLengthSample(
        long elementId,
        string? typeName,
        string? levelName,
        double lengthMillimeters,
        bool isStraight = true)
    {
        ElementId = elementId;
        TypeName = typeName ?? string.Empty;
        LevelName = levelName ?? string.Empty;
        LengthMillimeters = lengthMillimeters;
        IsStraight = isStraight;
    }

    /// <summary>The Revit element id.</summary>
    public long ElementId { get; }

    /// <summary>The curtain wall type name.</summary>
    public string TypeName { get; }

    /// <summary>The base level name.</summary>
    public string LevelName { get; }

    /// <summary>The location curve length in millimetres.</summary>
    public double LengthMillimeters { get; }

    /// <summary>Whether the location curve is a straight line, the only geometry the module rounds.</summary>
    public bool IsStraight { get; }
}
