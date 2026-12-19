using BimContour.Revit.LevelParameter.Core.Definitions;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     A localized scope choice for the «Параметризация элементов этажом» tab.
/// </summary>
public sealed class LevelScopeOption
{
    public LevelScopeOption(string label, LevelScope value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }

    public LevelScope Value { get; }
}
