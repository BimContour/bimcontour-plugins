using System;
using System.Collections.Generic;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>
///     The outcome of one assignment pass over the collected elements. A finished pass carries an
///     assignment for every element; a pass stopped by the user carries the assignments of the batches
///     that had already completed — those elements are classified, so the caller can show and write
///     them while the rest of the selection stays unprocessed.
/// </summary>
public sealed class AiAssignmentOutcome
{
    public AiAssignmentOutcome(
        IReadOnlyList<ElementCodeAssignment?> assignments,
        int totalElements,
        int processedElements,
        bool isCancelled)
    {
        if (assignments is null) throw new ArgumentNullException(nameof(assignments));
        if (totalElements < 0)
            throw new ArgumentOutOfRangeException(nameof(totalElements), totalElements, "Must not be negative");
        if (processedElements < 0 || processedElements > totalElements)
            throw new ArgumentOutOfRangeException(
                nameof(processedElements), processedElements, "Must be within the total element count");
        if (assignments.Count != totalElements)
            throw new ArgumentException("An outcome carries one entry per element", nameof(assignments));

        Assignments = assignments;
        TotalElements = totalElements;
        ProcessedElements = processedElements;
        IsCancelled = isCancelled;
    }

    /// <summary>
    ///     The assignment of every element, aligned with the input descriptors. <see langword="null" />
    ///     means the element was not processed because the pass was stopped before its batch finished;
    ///     a non-null entry with <c>Code = null</c> is an element the AI saw but did not classify.
    /// </summary>
    public IReadOnlyList<ElementCodeAssignment?> Assignments { get; }

    /// <summary>How many elements the pass covered.</summary>
    public int TotalElements { get; }

    /// <summary>How many elements belong to finished batches.</summary>
    public int ProcessedElements { get; }

    /// <summary>Whether the pass was stopped before it covered every element.</summary>
    public bool IsCancelled { get; }

    /// <summary>Whether the pass both ran to the end and was not cancelled.</summary>
    public bool IsComplete => !IsCancelled && ProcessedElements == TotalElements;
}
