using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

/// <summary>
///     The parameter lists of a report position: which parameters must be filled for an element
///     (<see cref="Required" />), which are calculated by the report (<see cref="Calculation" />),
///     the ordered specification columns (<see cref="Columns" />) and the fields used by the
///     formula.
/// </summary>
public sealed class PositionParameters
{
    private static readonly IReadOnlyList<string> NoNames = Array.Empty<string>();

    /// <summary>Creates the parameter lists.</summary>
    public PositionParameters(
        IReadOnlyList<string>? required,
        IReadOnlyList<string>? calculation,
        IReadOnlyList<string>? columns,
        IReadOnlyList<string>? formulaFields)
    {
        Required = required ?? NoNames;
        Calculation = calculation ?? NoNames;
        Columns = columns ?? NoNames;
        FormulaFields = formulaFields ?? NoNames;
    }

    /// <summary>The parameters that must be filled; the union of all rows of the position.</summary>
    public IReadOnlyList<string> Required { get; }

    /// <summary>The parameters the report calculates (area, volume, length, …).</summary>
    public IReadOnlyList<string> Calculation { get; }

    /// <summary>The ordered specification columns of the position.</summary>
    public IReadOnlyList<string> Columns { get; }

    /// <summary>The field paths used by the position's formula.</summary>
    public IReadOnlyList<string> FormulaFields { get; }

    /// <summary>
    ///     The columns a specification of this position shows: the export's ordered columns, or
    ///     the required parameters when the export has no columns.
    /// </summary>
    public IReadOnlyList<string> EffectiveColumns => Columns.Count > 0 ? Columns : Required;

    /// <summary>Whether the parameter is required for the position (ordinal comparison).</summary>
    public bool IsRequired(string parameterName) =>
        Required.Any(name => string.Equals(name, parameterName, StringComparison.Ordinal));
}
