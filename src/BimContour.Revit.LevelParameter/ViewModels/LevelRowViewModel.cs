using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     One editable row of the level table: whether the level participates, its display name and the
///     value written to the target parameter on its elements.
/// </summary>
public sealed partial class LevelRowViewModel : ObservableObject
{
    public LevelRowViewModel(string key, string name, bool isIncluded, string value)
    {
        Key = key;
        Name = name;
        _isIncluded = isIncluded;
        _value = value;
    }

    /// <summary>The level's stable key (its UniqueId), used to persist the row.</summary>
    public string Key { get; }

    /// <summary>The level's display name (read-only).</summary>
    public string Name { get; }

    [ObservableProperty] private bool _isIncluded;

    [ObservableProperty] private string _value;
}
