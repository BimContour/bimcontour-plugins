using System;

namespace BimContour.Revit.FilterAssigner.Core.Definitions;

/// <summary>
///     One row of an assignment result: the element and parameter of one write step, and its outcome.
/// </summary>
public sealed class AssignmentResultRow
{
    public AssignmentResultRow(
        long elementId,
        string category,
        string elementName,
        string parameterName,
        AssignmentStatus status,
        string? reason = null)
    {
        ElementId = elementId;
        Category = category ?? throw new ArgumentNullException(nameof(category));
        ElementName = elementName ?? throw new ArgumentNullException(nameof(elementName));
        ParameterName = parameterName ?? throw new ArgumentNullException(nameof(parameterName));
        Status = status;
        Reason = reason;
    }

    public long ElementId { get; }

    /// <summary>The category name of the element.</summary>
    public string Category { get; }

    /// <summary>The element name shown in the results table.</summary>
    public string ElementName { get; }

    /// <summary>The target parameter the value was written to (or attempted).</summary>
    public string ParameterName { get; }

    public AssignmentStatus Status { get; }

    /// <summary>The reason the step was skipped or failed; <see langword="null" /> on success.</summary>
    public string? Reason { get; }
}
