using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.PanelToWall.ViewModels;

/// <summary>
///     One entry of the fallback base wall type checkbox list on the «Настройки» tab.
/// </summary>
public sealed partial class SelectableTypeOption : ObservableObject
{
    /// <summary>Creates the option.</summary>
    /// <param name="name">The wall type name shown in the list.</param>
    /// <param name="isSelected">Whether the type is currently one of the fallback types.</param>
    public SelectableTypeOption(string name, bool isSelected)
    {
        Name = name;
        IsSelected = isSelected;
    }

    /// <summary>The wall type name.</summary>
    public string Name { get; }

    /// <summary>Whether the type is a fallback base wall type.</summary>
    [ObservableProperty] private bool _isSelected;
}
