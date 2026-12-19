using System;

namespace BimContour.Revit.LevelParameter.Core.Definitions;

/// <summary>
///     One level's saved assignment: whether the level participates in the fill and the value its
///     elements receive. The key is an opaque stable identifier of the level (its UniqueId), never a
///     name, so the assignment survives level renames.
/// </summary>
public sealed class LevelAssignment
{
    public LevelAssignment(string key, bool isIncluded, string value)
    {
        Key = string.IsNullOrWhiteSpace(key)
            ? throw new ArgumentException("Level key is required", nameof(key))
            : key;
        IsIncluded = isIncluded;
        Value = value ?? string.Empty;
    }

    public string Key { get; }

    public bool IsIncluded { get; }

    public string Value { get; }
}
