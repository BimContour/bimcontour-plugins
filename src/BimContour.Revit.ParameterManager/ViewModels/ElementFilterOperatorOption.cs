using BimContour.Revit.ParameterManager.Core.Definitions;

namespace BimContour.Revit.ParameterManager.ViewModels;

/// <summary>
///     A display label paired with an <see cref="ElementFilterOperator" />, for the rule operator combo.
/// </summary>
public sealed class ElementFilterOperatorOption
{
    public ElementFilterOperatorOption(string label, ElementFilterOperator value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }

    public ElementFilterOperator Value { get; }
}
