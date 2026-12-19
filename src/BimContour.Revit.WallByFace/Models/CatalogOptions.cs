namespace BimContour.Revit.WallByFace.Models;

/// <summary>One model category of the document: the portable <c>BuiltInCategory</c> key and its localized name.</summary>
public sealed class CategoryOption
{
    /// <summary>Creates the option.</summary>
    /// <param name="key">The portable <c>BuiltInCategory</c> name, e.g. <c>OST_Walls</c>.</param>
    /// <param name="displayName">The localized category name shown in the UI.</param>
    public CategoryOption(string key, string displayName)
    {
        Key = key;
        DisplayName = displayName;
    }

    /// <summary>The portable <c>BuiltInCategory</c> name persisted in the settings.</summary>
    public string Key { get; }

    /// <summary>The localized category name shown in the UI.</summary>
    public string DisplayName { get; }
}

/// <summary>
///     One document element type the created elements may use: a wall type for the wall target, a
///     profile type (fascia, gutter or slab edge) for the profile targets.
/// </summary>
public sealed class ElementTypeOption
{
    /// <summary>Creates the option.</summary>
    /// <param name="id">The element type id.</param>
    /// <param name="name">The element type name.</param>
    /// <param name="isCurtainWall">Whether the wall type is a curtain wall type.</param>
    public ElementTypeOption(long id, string name, bool isCurtainWall = false)
    {
        Id = id;
        Name = name;
        IsCurtainWall = isCurtainWall;
    }

    /// <summary>The element type id.</summary>
    public long Id { get; }

    /// <summary>The element type name.</summary>
    public string Name { get; }

    /// <summary>Whether the wall type is a curtain wall type.</summary>
    public bool IsCurtainWall { get; }
}

/// <summary>One level the created walls may be assigned to.</summary>
public sealed class LevelOption
{
    /// <summary>Creates the option.</summary>
    /// <param name="id">The level element id.</param>
    /// <param name="name">The level name.</param>
    /// <param name="elevationMillimeters">The level elevation in millimetres.</param>
    public LevelOption(long id, string name, double elevationMillimeters)
    {
        Id = id;
        Name = name;
        ElevationMillimeters = elevationMillimeters;
    }

    /// <summary>The level element id.</summary>
    public long Id { get; }

    /// <summary>The level name.</summary>
    public string Name { get; }

    /// <summary>The level elevation in millimetres.</summary>
    public double ElevationMillimeters { get; }
}
