using BimContour.Revit.ParameterManager.Core.Definitions;

namespace BimContour.Revit.ParameterManager.ViewModels;

/// <summary>
///     A display label paired with a <see cref="TransferMode" />, for the mode selector.
/// </summary>
public sealed class TransferModeOption
{
    public TransferModeOption(string label, TransferMode value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }

    public TransferMode Value { get; }
}
