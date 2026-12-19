using System;
using System.Collections.Generic;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>
///     The assignment of a run expanded back onto the elements: one pair per element the run
///     classified, in the collected order, plus the counters a stopped run reports. A type-level run
///     classifies far fewer units than it has elements, so the unit counters differ from the element
///     counters.
/// </summary>
public sealed class ClassificationExpansion
{
    public ClassificationExpansion(
        IReadOnlyList<(ElementDescriptor Descriptor, string? Code)> assignments,
        int processedElements,
        int processedUnits)
    {
        Assignments = assignments ?? throw new ArgumentNullException(nameof(assignments));
        if (processedElements < 0)
            throw new ArgumentOutOfRangeException(
                nameof(processedElements), processedElements, "Must not be negative");
        if (processedUnits < 0)
            throw new ArgumentOutOfRangeException(nameof(processedUnits), processedUnits, "Must not be negative");

        ProcessedElements = processedElements;
        ProcessedUnits = processedUnits;
    }

    /// <summary>The classified elements with their codes, in the collected order.</summary>
    public IReadOnlyList<(ElementDescriptor Descriptor, string? Code)> Assignments { get; }

    /// <summary>How many elements the finished units cover.</summary>
    public int ProcessedElements { get; }

    /// <summary>How many units were classified (finished batches of a stopped run included).</summary>
    public int ProcessedUnits { get; }
}
