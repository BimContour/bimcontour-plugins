using System;
using System.Collections.Generic;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     The outcome of <see cref="CodeWriter.Apply" />: the actual status of every plan row plus the
///     number of type writes and type duplicates that reached the model.
/// </summary>
public sealed class ApplyResult
{
    public ApplyResult(
        IReadOnlyList<(long ElementId, WriteStatus Status, string? Reason)> rowOutcomes,
        int typesWritten,
        int typesDuplicated)
    {
        RowOutcomes = rowOutcomes ?? throw new ArgumentNullException(nameof(rowOutcomes));
        TypesWritten = typesWritten;
        TypesDuplicated = typesDuplicated;
    }

    /// <summary>One outcome per plan row, in the order the elements were submitted.</summary>
    public IReadOnlyList<(long ElementId, WriteStatus Status, string? Reason)> RowOutcomes { get; }

    /// <summary>How many existing types received the code.</summary>
    public int TypesWritten { get; }

    /// <summary>How many type duplicates were created.</summary>
    public int TypesDuplicated { get; }
}
