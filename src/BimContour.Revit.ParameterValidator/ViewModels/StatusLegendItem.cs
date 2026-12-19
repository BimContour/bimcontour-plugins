using System.Windows.Media;
using BimContour.Revit.ParameterValidator.Core.Validation;

namespace BimContour.Revit.ParameterValidator.ViewModels;

/// <summary>
///     One colored chip of the report legend next to «Анализировать»: a status, its element count
///     and its color, shared with the table rows and the diagrams.
/// </summary>
public sealed record StatusLegendItem(ValidationStatus Status, int Count)
{
    /// <summary>The Russian status label, shared with the table rows.</summary>
    public string Label => ElementStatusLabel.For(Status);

    /// <summary>The status color, shared with the table rows.</summary>
    public Brush Brush => ElementStatusLabel.BrushFor(Status);
}
