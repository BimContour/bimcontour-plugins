namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>One labelled choice of a combo box: the persisted value and its localized label.</summary>
public sealed class OptionItem
{
    /// <summary>Creates the choice.</summary>
    public OptionItem(int value, string label)
    {
        Value = value;
        Label = label;
    }

    /// <summary>The persisted value.</summary>
    public int Value { get; }

    /// <summary>The label.</summary>
    public string Label { get; }
}
