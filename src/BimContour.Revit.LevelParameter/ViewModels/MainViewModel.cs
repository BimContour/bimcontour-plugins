using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     Represents the data and commands for the plugin window: the six tab view models and the
///     shared instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    /// <summary>The index of the «Виды для проверки» tab; entering it refreshes the table.</summary>
    public const int CheckViewsTabIndex = 2;

    /// <summary>The index of the «Планы» tab; entering it refreshes the table.</summary>
    public const int PlansTabIndex = 3;

    /// <summary>The index of the «3D» tab; entering it refreshes the table.</summary>
    public const int ThreeDTabIndex = 4;

    private readonly DocumentIdentityTracker _resultsDocument = new();

    [ObservableProperty] private int _selectedTabIndex;

    public MainViewModel(
        SetupTabViewModel setupTab,
        ParameterizeTabViewModel parameterizeTab,
        CheckViewsTabViewModel checkViewsTab,
        PlansTabViewModel plansTab,
        ThreeDTabViewModel threeDTab,
        ResultsTabViewModel resultsTab,
        InstructionManager instruction)
        : base(instruction)
    {
        SetupTab = setupTab;
        ParameterizeTab = parameterizeTab;
        CheckViewsTab = checkViewsTab;
        PlansTab = plansTab;
        ThreeDTab = threeDTab;
        ResultsTab = resultsTab;
    }

    public SetupTabViewModel SetupTab { get; }

    public ParameterizeTabViewModel ParameterizeTab { get; }

    public CheckViewsTabViewModel CheckViewsTab { get; }

    public PlansTabViewModel PlansTab { get; }

    public ThreeDTabViewModel ThreeDTab { get; }

    public ResultsTabViewModel ResultsTab { get; }

    /// <summary>
    ///     Binds the tab view models to the active document.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        // The selection command needs the current UI application; the rows themselves survive an
        // ordinary reopen and are cleared only when the document actually changes below.
        ResultsTab.Attach(uiApplication);

        // Results belong to the document that produced them: another document starts with an empty
        // table and cleared filters, while reopening the window keeps the last run visible.
        if (_resultsDocument.HasChanged(uiApplication.ActiveUIDocument?.Document))
            ResultsTab.Reset();

        SetupTab.Initialize(uiApplication);
        ParameterizeTab.Initialize(uiApplication);
        CheckViewsTab.Attach(uiApplication);

        // Templates and the stored choice load here, in the command's API context, so the
        // parameterization tab can carry the choice into the saved settings even if the user never
        // opened the view tabs.
        PlansTab.Initialize(uiApplication);
        ThreeDTab.Initialize(uiApplication);

        // The tab-change event only fires on switching; a window reopened on this tab refreshes
        // the table explicitly.
        if (SelectedTabIndex == CheckViewsTabIndex) CheckViewsTab.RefreshFromSetupTab();
        else if (SelectedTabIndex == PlansTabIndex) PlansTab.RefreshFromSetupTab();
        else if (SelectedTabIndex == ThreeDTabIndex) ThreeDTab.RefreshFromSetupTab();
    }

    partial void OnSelectedTabIndexChanged(int value)
    {
        if (value == CheckViewsTabIndex) CheckViewsTab.RefreshFromSetupTab();
        else if (value == PlansTabIndex) PlansTab.RefreshFromSetupTab();
        else if (value == ThreeDTabIndex) ThreeDTab.RefreshFromSetupTab();
    }
}
