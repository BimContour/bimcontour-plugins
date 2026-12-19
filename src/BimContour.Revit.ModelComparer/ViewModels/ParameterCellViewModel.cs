using BimContour.Revit.ModelComparer.Core.Parameters;

namespace BimContour.Revit.ModelComparer.ViewModels;

/// <summary>
///     One parameter cell of a «Параметры» row: the value when both models agree, «было → стало»
///     when they differ, the changed flag the table highlights and the full pair for the tooltip.
///     A cell of an element that exists in one model only shows that model's value and names the
///     model in the tooltip: there is no other side to compare with.
/// </summary>
public sealed class ParameterCellViewModel
{
    /// <summary>The marker of an empty value, so a filled cell is never mistaken for a blank one.</summary>
    public const string EmptyValueText = "—";

    /// <summary>Creates the cell of one compared parameter.</summary>
    /// <param name="value">The compared values of the parameter in both models.</param>
    /// <param name="oneSidedSide">
    ///     The only model the element exists in, when the row is a one-sided element;
    ///     <see langword="null" /> for a matched pair.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="value" /> is <see langword="null" />.</exception>
    public ParameterCellViewModel(ParameterComparisonValue value, ComparisonModelSide? oneSidedSide = null)
    {
        Value = value ?? throw new ArgumentNullException(nameof(value));
        OneSidedSide = oneSidedSide;
    }

    /// <summary>The compared values of the parameter in both models.</summary>
    public ParameterComparisonValue Value { get; }

    /// <summary>The only model the row's element exists in; <see langword="null" /> for a matched pair.</summary>
    public ComparisonModelSide? OneSidedSide { get; }

    /// <summary>The parameter name, the same as the column header.</summary>
    public string ParameterName => Value.ParameterName;

    /// <summary>Whether the value differs between the two models.</summary>
    public bool IsChanged => Value.IsChanged;

    /// <summary>
    ///     The value when both models agree, otherwise «было → стало»; an empty side reads as
    ///     <see cref="EmptyValueText" />. A one-sided cell shows the only existing model's value.
    /// </summary>
    public string DisplayText => OneSidedSide switch
    {
        ComparisonModelSide.Original => Format(Value.OriginalValue),
        ComparisonModelSide.Modified => Format(Value.ModifiedValue),
        _ => IsChanged
            ? $"{Format(Value.OriginalValue)} → {Format(Value.ModifiedValue)}"
            : Format(Value.OriginalValue)
    };

    /// <summary>The full pair of values, «старая: … / новая: …», for a cell truncated in the table.</summary>
    public string ToolTip => OneSidedSide switch
    {
        ComparisonModelSide.Original => $"старая: {Format(Value.OriginalValue)}",
        ComparisonModelSide.Modified => $"новая: {Format(Value.ModifiedValue)}",
        _ => $"старая: {Format(Value.OriginalValue)} / новая: {Format(Value.ModifiedValue)}"
    };

    private static string Format(string value) => value.Length == 0 ? EmptyValueText : value;
}
