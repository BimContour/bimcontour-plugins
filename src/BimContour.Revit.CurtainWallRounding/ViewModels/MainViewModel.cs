using Autodesk.Revit.UI;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.CurtainWallRounding.ViewModels;

/// <summary>
///     The data and commands of the plugin window: the «Округление» and «Результаты» tab view
///     models and the shared instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    [ObservableProperty] public partial int SelectedTabIndex { get; set; }

    /// <summary>Creates the window view model.</summary>
    public MainViewModel(
        SetupTabViewModel setupTab,
        ResultsTabViewModel resultsTab,
        InstructionManager instruction)
        : base(instruction)
    {
        SetupTab = setupTab;
        ResultsTab = resultsTab;
        SetupTab.RunCompleted += () => SelectedTabIndex = 1;
    }

    /// <summary>The «Округление» tab.</summary>
    public SetupTabViewModel SetupTab { get; }

    /// <summary>The «Результаты» tab.</summary>
    public ResultsTabViewModel ResultsTab { get; }

    /// <summary>Binds the window to the active document and loads the saved settings.</summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Initialize(UIApplication uiApplication) => SetupTab.Initialize(uiApplication);
}
