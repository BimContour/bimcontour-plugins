using BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     A selectable group for a shared parameter in the element properties: a
///     <see cref="ParameterTargetGroup"/> paired with its localized label.
/// </summary>
public sealed class ParameterGroupOption
{
    public ParameterGroupOption(ParameterTargetGroup group, string label)
    {
        Group = group;
        Label = label;
    }

    public ParameterTargetGroup Group { get; }

    public string Label { get; }
}
