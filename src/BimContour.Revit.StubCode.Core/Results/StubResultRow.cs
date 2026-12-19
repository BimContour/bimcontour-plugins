using System;
using BimContour.Revit.StubCode.Core.Definitions;
using BimContour.Revit.StubCode.Core.Planning;

namespace BimContour.Revit.StubCode.Core.Results;

/// <summary>
///     One row of the results table: the planned element, the final status and a short user-facing
///     explanation. The row never holds a Revit object, so it survives the run.
/// </summary>
public sealed class StubResultRow
{
    /// <summary>Creates the result row.</summary>
    /// <param name="row">The planned element.</param>
    /// <param name="status">The final status of the element.</param>
    /// <param name="message">A short user-facing explanation; <see langword="null" /> when there is nothing to say.</param>
    public StubResultRow(StubPlanRow row, StubResultStatus status, string? message)
    {
        Row = row ?? throw new ArgumentNullException(nameof(row));
        Status = status;
        Message = message;
    }

    /// <summary>The planned element.</summary>
    public StubPlanRow Row { get; }

    /// <summary>The final status of the element.</summary>
    public StubResultStatus Status { get; }

    /// <summary>A short user-facing explanation; <see langword="null" /> when there is nothing to say.</summary>
    public string? Message { get; }

    /// <summary>The id of the element, kept as a shortcut for the results table.</summary>
    public long ElementId => Row.Candidate.ElementId;

    /// <summary>Why the element is empty, kept as a shortcut for the results table.</summary>
    public EmptyElementReason Reason => Row.Candidate.Reason;
}
