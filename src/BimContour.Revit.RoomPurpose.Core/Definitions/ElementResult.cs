namespace BimContour.Revit.RoomPurpose.Core.Definitions;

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
        string floorNumber,
        string source,
        string reason)
    {
        ElementId = elementId;
        Category = category ?? string.Empty;
        ElementName = elementName ?? string.Empty;
        Status = status;
        WrittenValue = writtenValue ?? string.Empty;
        FloorNumber = floorNumber ?? string.Empty;
        Source = source ?? string.Empty;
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
    ///     The element's «Demo_Номер этажа» parameter value shown in the results table; empty when the
    ///     parameter is missing or unset.
    /// </summary>
    public string FloorNumber { get; }

    /// <summary>Where the value came from: the hatch rule, the wall rule, a room rule or the default.</summary>
    public string Source { get; }

    /// <summary>The human-readable reason the element was skipped; empty on success.</summary>
    public string Reason { get; }
}
