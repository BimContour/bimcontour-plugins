using System.Collections.ObjectModel;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.LinkedElementFinder.Services.Abstractions;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LinkedElementFinder.ViewModels;

/// <summary>
///     Represents the «Поиск» tab: the searchable models, the element id list, the search itself and
///     the reverse «Указать в модели» operation. Every Revit API call runs through
///     <see cref="RevitTaskExecutor" />; the results return to the UI through the dispatcher.
/// </summary>
public sealed partial class SearchTabViewModel : ObservableObject
{
    private const string NoDocumentMessage = "Откройте документ, чтобы искать элементы.";

    private readonly ILinkSourceCatalog _catalog;
    private readonly ILinkedElementSearchService _searchService;
    private readonly ILinkedElementViewService _viewService;
    private readonly ILinkedElementPicker _picker;
    private readonly ResultsTabViewModel _results;
    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<SearchTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private AppSettings? _loadedSettings;
    private IReadOnlyList<string> _selectedSourceKeys = Array.Empty<string>();
    private bool _sourcesLoaded;
    private string? _documentKey;

    [ObservableProperty] private string _idsText = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isError;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private SourceRowViewModel? _selectedSource;
    [ObservableProperty] private string _pickedElementMessage = string.Empty;

    /// <summary>Creates the tab view model.</summary>
    public SearchTabViewModel(
        ILinkSourceCatalog catalog,
        ILinkedElementSearchService searchService,
        ILinkedElementViewService viewService,
        ILinkedElementPicker picker,
        ResultsTabViewModel results,
        RevitTaskExecutor revit,
        ILogger<SearchTabViewModel> logger)
    {
        _catalog = catalog;
        _searchService = searchService;
        _viewService = viewService;
        _picker = picker;
        _results = results;
        _revit = revit;
        _logger = logger;
    }

    /// <summary>The searchable sources: the current document and every linked model.</summary>
    public ObservableCollection<SourceRowViewModel> Sources { get; } = new();

    /// <summary>
    ///     Shows or hides the plugin window while the interactive picker owns the Revit UI. The window
    ///     is assigned by <see cref="BimContour.Revit.LinkedElementFinder.Views.MainView" />.
    /// </summary>
    public Action<bool>? WindowVisibility { get; set; }

    /// <summary>
    ///     The live plugin settings; the settings tab's edits are applied before every operation.
    ///     Assigned by <see cref="MainViewModel" />.
    /// </summary>
    public Func<AppSettings>? SettingsProvider { get; set; }

    /// <summary>Keeps the UI application the commands run against; called on every window open.</summary>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    /// <summary>
    ///     Restores the search state of the previous session: the id list and the checked sources.
    ///     Sources that are not loaded yet receive their selection when the catalog arrives.
    /// </summary>
    public void ApplySettings(AppSettings settings)
    {
        _loadedSettings = settings;
        IdsText = settings.LastIds ?? string.Empty;
        _selectedSourceKeys = settings.SelectedSourceKeys ?? new List<string>();

        if (_sourcesLoaded) ApplySourceSelection();
    }

    /// <summary>
    ///     Writes the search state into the settings, so the next session opens with the same ids and
    ///     sources. Called by <see cref="MainViewModel.CollectSettings" />.
    /// </summary>
    public void CollectSessionState(AppSettings settings)
    {
        settings.LastIds = IdsText;
        settings.SelectedSourceKeys = Sources.Where(row => row.IsSelected).Select(row => row.Key).ToList();
    }

    private AppSettings CurrentSettings() => SettingsProvider?.Invoke() ?? _loadedSettings ?? new AppSettings();

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        IsError = isError;
    }

    partial void OnIsBusyChanged(bool value)
    {
        FindCommand.NotifyCanExecuteChanged();
        FindAndShowCommand.NotifyCanExecuteChanged();
        PickInModelCommand.NotifyCanExecuteChanged();
        LoadSelectedSourceCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedSourceChanged(SourceRowViewModel? value) => LoadSelectedSourceCommand.NotifyCanExecuteChanged();
}
