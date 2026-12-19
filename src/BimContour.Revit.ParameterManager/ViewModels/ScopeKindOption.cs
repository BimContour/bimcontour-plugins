using BimContour.Revit.ParameterManager.Core.Definitions;

namespace BimContour.Revit.ParameterManager.ViewModels;

/// <summary>
///     A display label paired with a <see cref="ScopeKind" />, for the scope combo boxes.
/// </summary>
public sealed class ScopeKindOption
{
    public ScopeKindOption(string label, ScopeKind value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }

    public ScopeKind Value { get; }
}
