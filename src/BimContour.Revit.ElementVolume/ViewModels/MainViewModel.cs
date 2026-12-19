using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.ElementVolume.ViewModels;

/// <summary>
///     Represents the data and commands for the plugin window: the settings and calculation tab view
///     models and the shared instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    private readonly DocumentIdentityTracker _calculationDocument = new();

    /// <summary>Creates the window view model.</summary>
    public MainViewModel(
        SettingsTabViewModel settingsTab,
        CalculationTabViewModel calculationTab,
        InstructionManager instruction)
        : base(instruction)
    {
        SettingsTab = settingsTab;
        CalculationTab = calculationTab;
    }

    /// <summary>The «Настройки» tab.</summary>
    public SettingsTabViewModel SettingsTab { get; }

    /// <summary>The «Расчёт» tab.</summary>
    public CalculationTabViewModel CalculationTab { get; }

    /// <summary>
    ///     Binds the tab view models to the active document. The settings are re-read on every open;
    ///     the results table is cleared when another document becomes active, because its element
    ///     ids mean nothing in the new document.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Initialize(UIApplication uiApplication)
    {
        SettingsTab.Initialize(uiApplication);
        CalculationTab.Attach(uiApplication);

        if (_calculationDocument.HasChanged(uiApplication.ActiveUIDocument?.Document))
            CalculationTab.Reset();
    }
}
