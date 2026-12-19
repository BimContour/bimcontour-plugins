using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LinkedElementFinder.ViewModels;

/// <summary>
///     Represents the data and commands of the plugin window: the three tab view models and the shared
///     instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    private readonly DocumentIdentityTracker _resultsDocument = new();
    private readonly DocumentIdentityTracker _settingsDocument = new();
    private readonly ILogger<MainViewModel> _logger;

    [ObservableProperty] private int _selectedTabIndex;

    /// <summary>Creates the main view model and wires the tabs to the shared settings source.</summary>
    public MainViewModel(
        SearchTabViewModel searchTab,
        ResultsTabViewModel resultsTab,
        SettingsTabViewModel settingsTab,
        InstructionManager instruction,
        ILogger<MainViewModel> logger)
        : base(instruction)
    {
        SearchTab = searchTab;
        ResultsTab = resultsTab;
        SettingsTab = settingsTab;
        _logger = logger;

        SearchTab.SettingsProvider = CollectSettings;
        ResultsTab.SettingsProvider = CollectSettings;
    }

    /// <summary>The «Поиск» tab.</summary>
    public SearchTabViewModel SearchTab { get; }

    /// <summary>The «Результаты» tab.</summary>
    public ResultsTabViewModel ResultsTab { get; }

    /// <summary>The «Настройки» tab.</summary>
    public SettingsTabViewModel SettingsTab { get; }

    /// <summary>The UI application of the last window open.</summary>
    public UIApplication? AttachedUiApplication { get; private set; }

    /// <summary>
    ///     Binds the window to the active document: loads the settings, restores the search state and
    ///     asks the «Поиск» tab to reload the searchable models.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        AttachedUiApplication = uiApplication;
        var document = uiApplication.ActiveUIDocument?.Document;

        var settings = LoadSettings();

        // A repeated ribbon click must not discard the ids typed in the search field or the unsaved
        // edits of the settings tab: the stored settings are re-applied only when the document changed.
        if (_settingsDocument.HasChanged(document))
        {
            SettingsTab.Load(settings);
            SearchTab.ApplySettings(settings);
        }

        SearchTab.Attach(uiApplication);
        ResultsTab.Attach(uiApplication);

        // A run made after a document switch belongs to that document: remembering its key keeps the
        // results visible when the window is reopened on the same document.
        if (ResultsTab.SourceDocumentKey is { } documentKey) _resultsDocument.Remember(documentKey);

        // Results belong to the document that produced them: another document starts with an empty
        // table, while reopening the window keeps the last run visible.
        if (_resultsDocument.HasChanged(document)) ResultsTab.Clear();

        ResultsTab.ApplySettings(settings);

        SearchTab.RefreshSources();
    }

    /// <summary>
    ///     The live state of the window as settings: the loaded file, the settings tab's form and the
    ///     search state. The geometry was already flushed into the same file by the window.
    /// </summary>
    public AppSettings CollectSettings()
    {
        var settings = LoadSettings();

        SettingsTab.ApplyTo(settings);
        SearchTab.CollectSessionState(settings);

        return settings;
    }

    private AppSettings LoadSettings()
    {
        try
        {
            return Host.GetService<JsonSettingsStore<AppSettings>>().Load();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "LinkedElementFinder: не удалось загрузить настройки.");
            return new AppSettings();
        }
    }
}
