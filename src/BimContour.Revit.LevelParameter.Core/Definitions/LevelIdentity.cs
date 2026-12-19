using System;

namespace BimContour.Revit.LevelParameter.Core.Definitions;

/// <summary>
///     A level of the current document: its opaque stable key and its display name.
/// </summary>
public sealed class LevelIdentity
{
    public LevelIdentity(string key, string name)
    {
        Key = string.IsNullOrWhiteSpace(key)
            ? throw new ArgumentException("Level key is required", nameof(key))
            : key;
        Name = name ?? string.Empty;
    }

    public string Key { get; }

    public string Name { get; }
}
