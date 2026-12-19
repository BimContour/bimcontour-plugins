using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.ParameterValidator.ViewModels;

/// <summary>
///     Represents the data and commands for the plugin window: the «Отчёт» and «Настройка» tabs and
///     the shared instruction opener.
/// </summary>
public sealed class MainViewModel : PluginMainViewModelBase
{
    private readonly DocumentIdentityTracker _reportDocument = new();

    public MainViewModel(
        SettingsTabViewModel settingsTab,
        ReportTabViewModel reportTab,
        InstructionManager instruction)
        : base(instruction)
    {
        SettingsTab = settingsTab;
        ReportTab = reportTab;
    }

    public SettingsTabViewModel SettingsTab { get; }

    public ReportTabViewModel ReportTab { get; }

    /// <summary>The UI application of the last window open, for the settings flush.</summary>
    public UIApplication? AttachedUiApplication { get; private set; }

    /// <summary>
    ///     Binds the tab view models to the active document. Runs inside the command's API context:
    ///     the document settings are loaded here, and the results of another document are cleared.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        AttachedUiApplication = uiApplication;
        var document = uiApplication.ActiveUIDocument?.Document;

        ReportTab.Attach(uiApplication);

        // A run made after a document switch belongs to that document: remembering its key keeps
        // the results visible when the window is reopened on the same document.
        if (ReportTab.SourceDocumentKey is { } documentKey) _reportDocument.Remember(documentKey);

        // Results belong to the document that produced them: another document starts with an empty
        // table and cleared diagrams, while reopening the window keeps the last run visible.
        if (_reportDocument.HasChanged(document)) ReportTab.Reset();

        SettingsTab.Initialize(uiApplication);
    }
}
