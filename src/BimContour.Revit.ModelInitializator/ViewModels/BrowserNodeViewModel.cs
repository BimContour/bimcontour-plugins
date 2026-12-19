using System.Collections.ObjectModel;
using Autodesk.Revit.DB;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     A node of the save tab's project-browser tree: either a collapsible folder or a selectable
///     leaf (a view or a schedule).
/// </summary>
public sealed partial class BrowserNodeViewModel : ObservableObject
{
    /// <summary>
    ///     Creates a folder node.
    /// </summary>
    public BrowserNodeViewModel(string name)
    {
        Name = name;
        Id = ElementId.InvalidElementId;
        IsFolder = true;
    }

    /// <summary>
    ///     Creates a leaf node for the given view or schedule.
    /// </summary>
    public BrowserNodeViewModel(string name, ElementId id)
    {
        Name = name;
        Id = id;
        IsFolder = false;
    }

    public string Name { get; }

    public ElementId Id { get; }

    public bool IsFolder { get; }

    public ObservableCollection<BrowserNodeViewModel> Children { get; } = new();

    [ObservableProperty]
    private bool _isChecked;
}
