using System;

namespace BimContour.Revit.CodeSchedules.Core.Classification;

/// <summary>
///     The state of one parameter column of the classifier table for a single position row: whether the
///     parameter becomes a schedule field (the cell checkbox) and, for a paired value column, the
///     filter value stored next to it.
/// </summary>
public sealed class ClassifierFieldState
{
    /// <summary>
    ///     Creates the field state.
    /// </summary>
    /// <param name="name">The parameter name from the table header, e.g. «Demo_Описание».</param>
    /// <param name="checked">Whether the row's checkbox for this parameter is active.</param>
    /// <param name="value">The paired filter value, when the row stores one.</param>
    /// <param name="isPaired">
    ///     Whether the column is one of two adjacent same-named columns: a checkbox followed by a
    ///     value, so a non-empty value is one of the parameter's valid values.
    /// </param>
    public ClassifierFieldState(string name, bool @checked, string? value, bool isPaired = false)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("The parameter name must not be empty.", nameof(name));

        Name = name!.Trim();
        Checked = @checked;
        Value = string.IsNullOrWhiteSpace(value) ? null : value!.Trim();
        IsPaired = isPaired;
    }

    /// <summary>
    ///     The parameter name from the table header.
    /// </summary>
    public string Name { get; }

    /// <summary>
    ///     Whether the checkbox is active: the parameter becomes a field of the code's schedule.
    /// </summary>
    public bool Checked { get; }

    /// <summary>
    ///     The paired filter value from the second column of a value pair (e.g. «Собственник
    ///     (офис)» next to «Demo_Тип помещения»), or <see langword="null" /> when the row stores none.
    /// </summary>
    public string? Value { get; }

    /// <summary>
    ///     Whether the parameter column is a (checkbox, value) pair of adjacent same-named columns.
    ///     Only paired columns carry lists of valid values.
    /// </summary>
    public bool IsPaired { get; }
}
