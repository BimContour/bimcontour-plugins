namespace BimContour.Revit.CurtainWallRounding.ViewModels;

/// <summary>A localized selector item: the enum value and the label shown in the drop-down.</summary>
/// <typeparam name="TValue">The enum type of the option value.</typeparam>
public sealed class ChoiceOption<TValue> where TValue : struct
{
    /// <summary>Creates a selector item.</summary>
    /// <param name="value">The enum value bound to the view model.</param>
    /// <param name="label">The localized label shown in the drop-down.</param>
    public ChoiceOption(TValue value, string label)
    {
        Value = value;
        Label = label;
    }

    /// <summary>The enum value.</summary>
    public TValue Value { get; }

    /// <summary>The localized label shown in the drop-down.</summary>
    public string Label { get; }

    /// <inheritdoc />
    public override string ToString() => Label;
}
