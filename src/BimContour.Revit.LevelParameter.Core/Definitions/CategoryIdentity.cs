using System;

namespace BimContour.Revit.LevelParameter.Core.Definitions;

/// <summary>
///     A model category of the current document: its element id (stable within the document) and its
///     display name. Used for the «Кроме категорий» exclusion list.
/// </summary>
public sealed class CategoryIdentity
{
    public CategoryIdentity(long id, string name)
    {
        Id = id;
        Name = name ?? string.Empty;
    }

    public long Id { get; }

    public string Name { get; }
}
