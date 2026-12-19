using Autodesk.Revit.UI;

namespace BimContour.Revit.LinkedElementFinder.Services.Abstractions;

/// <summary>
///     An element picked in a linked model (the reverse of the search: get the Id of what the user
///     points at).
/// </summary>
public sealed class PickedLinkedElement
{
    /// <summary>Creates the picked element description.</summary>
    /// <param name="sourceKey">The source key of the linked model.</param>
    /// <param name="sourceName">The link name.</param>
    /// <param name="elementId">The element id inside the linked model.</param>
    /// <param name="elementName">The element name, when Revit reports one.</param>
    /// <param name="categoryName">The category name, when Revit reports one.</param>
    public PickedLinkedElement(string sourceKey, string sourceName, long elementId, string? elementName, string? categoryName)
    {
        SourceKey = sourceKey;
        SourceName = sourceName;
        ElementId = elementId;
        ElementName = elementName;
        CategoryName = categoryName;
    }

    /// <summary>The source key of the linked model.</summary>
    public string SourceKey { get; }

    /// <summary>The link name.</summary>
    public string SourceName { get; }

    /// <summary>The element id inside the linked model.</summary>
    public long ElementId { get; }

    /// <summary>The element name.</summary>
    public string? ElementName { get; }

    /// <summary>The category name.</summary>
    public string? CategoryName { get; }
}

/// <summary>
///     Picks an element in a linked model interactively and reads its id.
/// </summary>
public interface ILinkedElementPicker
{
    /// <summary>
    ///     Runs <c>PickObject(ObjectType.LinkedElement)</c> in the active view. Returns
    ///     <see langword="null" /> when the user cancelled (Esc). Runs on the Revit thread.
    /// </summary>
    PickedLinkedElement? Pick(UIApplication uiApplication);
}
