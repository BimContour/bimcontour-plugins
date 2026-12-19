using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.DuplicateFinder.ViewModels;

/// <summary>
///     Represents the data and commands of the plugin window: the two tab view models and the shared
///     instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    private const int ResultsTabIndex = 1;

    private readonly DocumentIdentityTracker _document = new();
    private readonly DocumentIdentityTracker _settingsDocument = new();
    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<MainViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    [ObservableProperty] private int _selectedTabIndex;

    /// <summary>Creates the main view model and wires the tabs together.</summary>
    public MainViewModel(
        CheckTabViewModel checkTab,
        ResultsTabViewModel resultsTab,
        RevitTaskExecutor revit,
        InstructionManager instruction,
        ILogger<MainViewModel> logger)
        : base(instruction)
    {
        CheckTab = checkTab;
        ResultsTab = resultsTab;
        _revit = revit;
        _logger = logger;

        // A successful check switches the window to its results: the user came for the table.
        CheckTab.RunCompleted += OnRunCompleted;
        ResultsTab.ReportUpdated += CheckTab.ApplyUpdatedReport;
    }

    /// <summary>The «Проверка» tab.</summary>
    public CheckTabViewModel CheckTab { get; }

    /// <summary>The «Результаты» tab.</summary>
    public ResultsTabViewModel ResultsTab { get; }

    /// <summary>The UI application of the last window open.</summary>
    public UIApplication? AttachedUiApplication { get; private set; }

    /// <summary>
    ///     Binds the window to the active document: loads the settings, attaches the tabs and clears
    ///     the results of a document the window is no longer looking at.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        AttachedUiApplication = uiApplication;
        var document = uiApplication.ActiveUIDocument?.Document;

        // A repeated ribbon click must not discard the tolerance the user is still editing: the stored
        // settings are re-read only when the document changed (or on the first open in this session).
        if (_settingsDocument.HasChanged(document)) CheckTab.ApplySettings(LoadSettings());

        CheckTab.Attach(uiApplication);
        ResultsTab.Attach(uiApplication);

        // Results belong to the document that produced them: another document starts with an empty
        // table, while reopening the window on the same document keeps the last run visible. The
        // category catalog is loaded by Attach, so the reload below only matters on a later change.
        if (ResultsTab.SourceDocumentKey is { } documentKey) _document.Remember(documentKey);
        if (_document.HasChanged(document)) ResetForDocumentChange();
    }

    /// <summary>
    ///     Called by the window on every activation: the window is modeless, so the user may have
    ///     switched documents while it stayed open. The document is read on the Revit thread — a
    ///     <see cref="UIApplication" /> wrapper captured in the command context must not be
    ///     dereferenced from a WPF event handler (see the repo gotcha on foreign-context wrappers).
    /// </summary>
    public void OnWindowActivated()
    {
        var uiApplication = AttachedUiApplication;
        if (uiApplication is null) return;

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null) return;
                if (!_document.HasChanged(document)) return;

                _dispatcher.InvokeIfNeeded(ResetForDocumentChange);
            }
            catch (Exception exception)
            {
                // The document may be closing: there is nothing to compare, and the WPF handler must
                // not see an exception.
                _logger.LogWarning(exception, "DuplicateFinder: не удалось проверить активный документ при активации окна.");
            }
        });
    }

    /// <summary>The live check parameters as plugin settings. The window geometry is saved by itself.</summary>
    public AppSettings CollectSettings()
    {
        var settings = LoadSettings();
        CheckTab.ApplyTo(settings);
        return settings;
    }

    private void OnRunCompleted(string documentKey)
    {
        // The run has just read this document: a later activation on the same document must not
        // discard the rows the user is looking at.
        _document.Remember(documentKey);
        SelectedTabIndex = ResultsTabIndex;
    }

    private void ResetForDocumentChange()
    {
        ResultsTab.Clear();
        CheckTab.ResetRun();
        CheckTab.ReloadCategories();
    }

    private AppSettings LoadSettings()
    {
        try
        {
            return Host.GetService<JsonSettingsStore<AppSettings>>().Load();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "DuplicateFinder: не удалось загрузить настройки.");
            return new AppSettings();
        }
    }
}
