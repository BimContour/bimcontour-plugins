using System;
using System.Collections.Generic;

namespace BimContour.Revit.ModelComparer.Core.Parameters;

/// <summary>
///     The outcome of comparing the required parameters of one classifier code: the parameter
///     columns, one row per matched pair of the code plus one row per element of the code that
///     exists in one model only, and the counters of the rows with changes and of the one-sided rows.
/// </summary>
public sealed class ParameterComparisonReport
{
    /// <summary>Creates the report of one code.</summary>
    /// <param name="code">The compared classifier code.</param>
    /// <param name="parameterNames">The required parameter names in the display (column) order.</param>
    /// <param name="rows">The compared rows in the order of the pairs and the one-sided elements.</param>
    /// <exception cref="ArgumentNullException">The code, the parameter list or the row list is <see langword="null" />.</exception>
    public ParameterComparisonReport(
        string code,
        IReadOnlyList<string> parameterNames,
        IReadOnlyList<ParameterComparisonRow> rows)
    {
        Code = code ?? throw new ArgumentNullException(nameof(code));
        ParameterNames = parameterNames ?? throw new ArgumentNullException(nameof(parameterNames));
        Rows = rows ?? throw new ArgumentNullException(nameof(rows));

        var rowsWithChanges = 0;
        var onlyInOriginal = 0;
        var onlyInModified = 0;
        foreach (var row in Rows)
        {
            if (row is null) continue;

            if (row.HasChanges) rowsWithChanges++;
            if (row.IsOnlyInOriginal) onlyInOriginal++;
            if (row.IsOnlyInModified) onlyInModified++;
        }

        RowsWithChanges = rowsWithChanges;
        OnlyInOriginalCount = onlyInOriginal;
        OnlyInModifiedCount = onlyInModified;
    }

    /// <summary>The compared classifier code.</summary>
    public string Code { get; }

    /// <summary>The required parameter names in the display (column) order.</summary>
    public IReadOnlyList<string> ParameterNames { get; }

    /// <summary>The compared rows in the order of the pairs and the one-sided elements.</summary>
    public IReadOnlyList<ParameterComparisonRow> Rows { get; }

    /// <summary>The number of rows with at least one changed required parameter.</summary>
    public int RowsWithChanges { get; }

    /// <summary>The number of rows of elements that exist in the old model only.</summary>
    public int OnlyInOriginalCount { get; }

    /// <summary>The number of rows of elements that exist in the new model only.</summary>
    public int OnlyInModifiedCount { get; }
}
