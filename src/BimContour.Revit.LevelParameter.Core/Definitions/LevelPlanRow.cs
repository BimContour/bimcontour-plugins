using System;

namespace BimContour.Revit.LevelParameter.Core.Definitions;

/// <summary>
///     One row of the level table after the stored settings have been merged with the document's
///     current levels: key, display name, participation flag and the value to write.
/// </summary>
public sealed class LevelPlanRow
{
    public LevelPlanRow(string key, string name, bool isIncluded, string value)
    {
        Key = string.IsNullOrWhiteSpace(key)
            ? throw new ArgumentException("Level key is required", nameof(key))
            : key;
        Name = name ?? string.Empty;
        IsIncluded = isIncluded;
        Value = value ?? string.Empty;
    }

    public string Key { get; }

    public string Name { get; }

    public bool IsIncluded { get; }

    public string Value { get; }
}
