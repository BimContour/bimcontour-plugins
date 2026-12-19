using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelComparer.ViewModels;

/// <summary>
///     Represents the data and commands of the plugin window: the three tab view models and the
///     shared instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    private const int DashboardTabIndex = 1;

    private readonly RevitTaskExecutor _revit;
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<MainViewModel> _logger;

    [ObservableProperty] private int _selectedTabIndex;

    /// <summary>Creates the main view model and wires the tabs together.</summary>
    /// <param name="compareTab">The «Сравнение» tab.</param>
    /// <param name="dashboardTab">The «Дашборд» tab.</param>
    /// <param name="parametersTab">The «Параметры» tab.</param>
    /// <param name="resultsTab">The «Результаты» tab.</param>
    /// <param name="revit">Runs the document list refresh on the Revit main thread.</param>
    /// <param name="store">The plugin settings store.</param>
    /// <param name="instruction">Opens the plugin help in the browser.</param>
    /// <param name="logger">The plugin log.</param>
    public MainViewModel(
        CompareTabViewModel compareTab,
        DashboardTabViewModel dashboardTab,
        ParametersTabViewModel parametersTab,
        ResultsTabViewModel resultsTab,
        RevitTaskExecutor revit,
        JsonSettingsStore<AppSettings> store,
        InstructionManager instruction,
        ILogger<MainViewModel> logger)
        : base(instruction)
    {
        CompareTab = compareTab;
        DashboardTab = dashboardTab;
        ParametersTab = parametersTab;
        ResultsTab = resultsTab;
        _revit = revit;
        _store = store;
        _logger = logger;

        // A successful comparison switches the window to the dashboard: the user came for the summary.
        CompareTab.RunCompleted += OnRunCompleted;
    }

    /// <summary>The «Сравнение» tab.</summary>
    public CompareTabViewModel CompareTab { get; }

    /// <summary>The «Дашборд» tab.</summary>
    public DashboardTabViewModel DashboardTab { get; }

    /// <summary>The «Параметры» tab.</summary>
    public ParametersTabViewModel ParametersTab { get; }

    /// <summary>The «Результаты» tab.</summary>
    public ResultsTabViewModel ResultsTab { get; }

    /// <summary>
    ///     Binds the window to the live Revit application: loads the comparison settings and reloads
    ///     the list of open documents. Called by the manager on every window open.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Initialize(UIApplication uiApplication)
    {
        CompareTab.Attach(uiApplication);
        ResultsTab.Attach(uiApplication);
        DashboardTab.Attach(uiApplication);
        ParametersTab.Attach(uiApplication);

        var settings = LoadSettings();
        CompareTab.ApplySettings(settings);
        ParametersTab.ApplySettings(settings);

        // The command already runs in the API context: the list is read right away.
        CompareTab.RefreshDocuments();
    }

    /// <summary>
    ///     Called by the window on every activation: the window is modeless, so documents may have
    ///     been opened or closed while it stayed hidden. The list is reloaded on the Revit thread;
    ///     the comparison results are kept, because the selection activates the model it points at.
    /// </summary>
    public void OnWindowActivated() => _revit.Post(CompareTab.RefreshDocuments);

    /// <summary>The live comparison parameters as plugin settings. The window geometry is saved by itself.</summary>
    public AppSettings CollectSettings()
    {
        var settings = LoadSettings();
        CompareTab.ApplyTo(settings);
        ParametersTab.ApplyTo(settings);
        return settings;
    }

    private void OnRunCompleted() => SelectedTabIndex = DashboardTabIndex;

    private AppSettings LoadSettings()
    {
        try
        {
            return _store.Load();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "ModelComparer: не удалось загрузить настройки.");
            return new AppSettings();
        }
    }
}
