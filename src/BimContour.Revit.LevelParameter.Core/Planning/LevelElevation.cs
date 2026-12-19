using System;

namespace BimContour.Revit.LevelParameter.Core.Planning;

/// <summary>
///     A level's elevation for height-band assignment: its stable key and its datum height. The
///     caller supplies the list ascending by elevation.
/// </summary>
public sealed class LevelElevation
{
    public LevelElevation(string key, double elevation)
    {
        Key = string.IsNullOrWhiteSpace(key)
            ? throw new ArgumentException("Level key is required", nameof(key))
            : key;
        Elevation = elevation;
    }

    public string Key { get; }

    public double Elevation { get; }
}
