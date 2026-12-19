using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.ElementLength.ViewModels;

/// <summary>
///     Represents the data and commands for the plugin window: the two tab view models and the
///     shared instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    private readonly DocumentIdentityTracker _groupsDocument = new();

    public MainViewModel(
        GroupsTabViewModel groupsTab,
        SettingsTabViewModel settingsTab,
        InstructionManager instruction)
        : base(instruction)
    {
        GroupsTab = groupsTab;
        SettingsTab = settingsTab;
    }

    public GroupsTabViewModel GroupsTab { get; }

    public SettingsTabViewModel SettingsTab { get; }

    /// <summary>
    ///     Binds the tab view models to the active document. The groups belong to the document that
    ///     produced them: another document starts with an empty table, while reopening the window
    ///     keeps the last run visible and restores the stored masses onto the matching rows.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        GroupsTab.Attach(uiApplication);

        if (_groupsDocument.HasChanged(uiApplication.ActiveUIDocument?.Document))
            GroupsTab.Reset();

        var stored = SettingsTab.Initialize(uiApplication);
        GroupsTab.ApplyStoredAssignments(stored?.MassAssignments);
    }
}
