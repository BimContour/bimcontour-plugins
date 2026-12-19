namespace BimContour.Revit.ElementVolume.Services;

/// <summary>
///     One model category offered in the settings: its element id (persisted in the plugin settings)
///     and the localized display name Revit reports. A subcategory keeps the id of its parent
///     category, so a selection made before subcategories were offered can inherit them.
/// </summary>
public sealed class ElementVolumeCategory
{
    /// <summary>Creates the category option.</summary>
    /// <param name="id">The category element id.</param>
    /// <param name="name">The localized category name; a subcategory is qualified by the parent.</param>
    /// <param name="parentId">The parent category id, or zero for a top-level category.</param>
    public ElementVolumeCategory(long id, string name, long parentId = 0)
    {
        Id = id;
        Name = name ?? string.Empty;
        ParentId = parentId;
    }

    /// <summary>The category element id, used to persist the selection.</summary>
    public long Id { get; }

    /// <summary>The localized category name.</summary>
    public string Name { get; }

    /// <summary>The parent category id, or zero for a top-level category.</summary>
    public long ParentId { get; }
}
