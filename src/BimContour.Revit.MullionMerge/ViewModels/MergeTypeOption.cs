using BimContour.Revit.MullionMerge.Core.Definitions;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.MullionMerge.ViewModels;

/// <summary>Checkable Revit type loaded from the active document for the settings rule.</summary>
public sealed partial class MergeTypeOption : ObservableObject
{
    [ObservableProperty] private bool _isSelected;

    public MergeTypeOption(CurtainWallTypeInfo info, bool isSelected)
    {
        TypeId = info.TypeId;
        Name = info.Name;
        Count = info.Count;
        IsSelected = isSelected;
    }

    public long TypeId { get; }

    public string Name { get; }

    public int Count { get; }

    public string DisplayText => Name + " — " + Count + " шт.";

}
