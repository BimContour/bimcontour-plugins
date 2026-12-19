using BimContour.Revit.StubCode.Core.Definitions;

namespace BimContour.Revit.StubCode.Core.Scanning;

/// <summary>
///     One element found by the scan: a plain snapshot without Revit objects, so the planning and the
///     results can be unit tested. Ids are document-local.
/// </summary>
public sealed class StubCandidate
{
    /// <summary>Creates the candidate snapshot.</summary>
    /// <param name="elementId">The element id.</param>
    /// <param name="typeId">The id of the element type; equal to <paramref name="elementId" /> for an element without a type.</param>
    /// <param name="categoryName">The category name.</param>
    /// <param name="familyName">The family name of a family instance; empty otherwise.</param>
    /// <param name="typeName">The type name; empty when the element has no type.</param>
    /// <param name="elementName">The element name; empty when the element has none.</param>
    /// <param name="reason">Why the element is empty.</param>
    /// <param name="currentCode">The code already stored in the type parameter; <see langword="null" /> when absent.</param>
    /// <param name="writable">Whether the code parameter of the element type can be written.</param>
    public StubCandidate(
        long elementId,
        long typeId,
        string categoryName,
        string familyName,
        string typeName,
        string elementName,
        EmptyElementReason reason,
        string? currentCode,
        bool writable)
    {
        ElementId = elementId;
        TypeId = typeId;
        CategoryName = categoryName ?? string.Empty;
        FamilyName = familyName ?? string.Empty;
        TypeName = typeName ?? string.Empty;
        ElementName = elementName ?? string.Empty;
        Reason = reason;
        CurrentCode = currentCode;
        IsWritable = writable;
    }

    /// <summary>The element id.</summary>
    public long ElementId { get; }

    /// <summary>The id of the element type; equal to <see cref="ElementId" /> for an element without a type.</summary>
    public long TypeId { get; }

    /// <summary>The category name.</summary>
    public string CategoryName { get; }

    /// <summary>The family name of a family instance; empty otherwise.</summary>
    public string FamilyName { get; }

    /// <summary>The type name; empty when the element has no type.</summary>
    public string TypeName { get; }

    /// <summary>The element name; empty when the element has none.</summary>
    public string ElementName { get; }

    /// <summary>Why the element is empty.</summary>
    public EmptyElementReason Reason { get; }

    /// <summary>The code already stored in the type parameter; <see langword="null" /> when the parameter has no value.</summary>
    public string? CurrentCode { get; }

    /// <summary>Whether the code parameter of the element type can be written.</summary>
    public bool IsWritable { get; }
}
