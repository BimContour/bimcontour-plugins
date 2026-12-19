namespace BimContour.Revit.SectionParameter.Core.Definitions;

/// <summary>
///     The outcome of applying the fill to one element: what was written (or the current parameter
///     value when nothing changed) and, for a skipped element, the reason. The category and element
///     name identify the row in the results table.
/// </summary>
public sealed class ElementResult
{
    public ElementResult(
        long elementId,
        string category,
        string elementName,
        ElementStatus status,
        string writtenValue,
        string reason)
    {
        ElementId = elementId;
        Category = category ?? string.Empty;
        ElementName = elementName ?? string.Empty;
        Status = status;
        WrittenValue = writtenValue ?? string.Empty;
        Reason = reason ?? string.Empty;
    }

    /// <summary>The element's Revit id.</summary>
    public long ElementId { get; }

    /// <summary>The element's category name; empty when the element has no category.</summary>
    public string Category { get; }

    /// <summary>The element's name shown in the results table.</summary>
    public string ElementName { get; }

    public ElementStatus Status { get; }

    /// <summary>
    ///     The value written into the parameter, or the parameter's current value when
    ///     <see cref="Status" /> is <see cref="ElementStatus.Unchanged" />; empty when the element was
    ///     skipped.
    /// </summary>
    public string WrittenValue { get; }

    /// <summary>
    ///     The human-readable reason the element was skipped, or the note explaining the written
    ///     value; empty when there is nothing to add.
    /// </summary>
    public string Reason { get; }
}
