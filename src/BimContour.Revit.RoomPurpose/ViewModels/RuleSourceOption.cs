using BimContour.Revit.RoomPurpose.Core.Rules;

namespace BimContour.Revit.RoomPurpose.ViewModels;

/// <summary>
///     One option of the rule source combo: the source value and its Russian label.
/// </summary>
public sealed class RuleSourceOption
{
    public RuleSourceOption(RuleSource source, string label)
    {
        Source = source;
        Label = label;
    }

    public RuleSource Source { get; }

    public string Label { get; }
}
