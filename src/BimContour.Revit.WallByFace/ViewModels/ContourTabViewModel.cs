using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Core.ElementFilter;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.WallByFace.Core.Definitions;
using BimContour.Revit.WallByFace.Core.Results;
using BimContour.Revit.WallByFace.Models;
using BimContour.Revit.WallByFace.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>
///     The «Контур стен» tab of the «Элементы по граням» window: the wall filter (categories and
///     parameter rules), the element source, the wall type and the offset parameters, plus the two run
///     commands. The rows of a run go to the window's shared «Результаты» tab. Document reads happen in
///     the command context that opens the window; the runs themselves are posted to the Revit thread
///     through the shared external-event executor under the shared progress window.
/// </summary>
public sealed partial class ContourTabViewModel : StatusViewModelBase
{
    /// <summary>The largest accepted offset distance from the wall axis, in millimetres.</summary>
    private const double MaximumDistanceMillimeters = 100_000;

    private readonly ContourCatalogService _catalog;
    private readonly ContourBuildService _build;
    private readonly ResultsTabViewModel _resultsTab;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<ContourTabViewModel> _logger;
    private readonly ICollectionView _categoriesView;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private Document? _document;
    private string? _documentKey;

    /// <summary>The number of the pending parameter-name read; a stale read is dropped by its number.</summary>
    private int _parameterNamesRequest;

    /// <summary>Whether the category checks are being restored, so the parameter read is not queued.</summary>
    private bool _suppressParameterNamesRefresh;

    /// <summary>Creates the contour tab.</summary>
    /// <param name="catalog">Lists the filter and build choices of the document.</param>
    /// <param name="build">Checks and builds the offset contour of the walls.</param>
    /// <param name="resultsTab">The window's shared results tab that receives the rows of a run.</param>
    /// <param name="revit">Runs the document reads and the build on the Revit main thread.</param>
    /// <param name="progress">Shows the progress window during a run.</param>
    /// <param name="store">Persists the setup when a run starts.</param>
    /// <param name="logger">Logs the failed runs and the failed optional reads.</param>
    public ContourTabViewModel(
        ContourCatalogService catalog,
        ContourBuildService build,
        ResultsTabViewModel resultsTab,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        JsonSettingsStore<AppSettings> store,
        ILogger<ContourTabViewModel> logger)
    {
        _catalog = catalog;
        _build = build;
        _resultsTab = resultsTab;
        _revit = revit;
        _progress = progress;
        _store = store;
        _logger = logger;

        _categoriesView = CollectionViewSource.GetDefaultView(Categories);
        _categoriesView.Filter = FilterCategory;
    }

    /// <summary>
    ///     Raised on the UI thread after a build that created contour walls, with the key of the
    ///     document that produced the rows. The main view model switches the window to «Результаты» and
    ///     follows that document, so the next window open does not reset the table it has just filled.
    /// </summary>
    public event Action<string>? RunCompleted;

    /// <summary>The model categories the contour filter may use.</summary>
    public ObservableCollection<ContourCategoryItemViewModel> Categories { get; } = new();

    /// <summary>
    ///     The category list filtered by <see cref="CategorySearchText" />, so a long category list can
    ///     be searched by name; the checked categories filter the list, not the selection.
    /// </summary>
    public ICollectionView CategoriesView => _categoriesView;

    /// <summary>
    ///     The search text of the category list: the list shows the matching categories only, the
    ///     checked ones stay checked.
    /// </summary>
    [ObservableProperty] private string _categorySearchText = string.Empty;

    /// <summary>The parameter rules of the contour filter, combined with AND.</summary>
    public ObservableCollection<ContourRuleRowViewModel> Rules { get; } = new();

    /// <summary>The wall types the new contour can be built with.</summary>
    public ObservableCollection<ContourWallTypeOption> WallTypes { get; } = new();

    /// <summary>The parameter name suggestions of the rules table.</summary>
    public ObservableCollection<string> ParameterNames { get; } = new();

    /// <summary>Where the walls come from: the whole project or the active view.</summary>
    public IReadOnlyList<OptionItem> Sources => ContourOptionCatalog.Sources;

    /// <summary>The side the new contour goes to: inside or outside the source contour.</summary>
    public IReadOnlyList<OptionItem> Directions => ContourOptionCatalog.Directions;

    /// <summary>How the offset is measured: flush with the wall face or from the wall axis.</summary>
    public IReadOnlyList<OptionItem> Modes => ContourOptionCatalog.Modes;

    /// <summary>The operator choices of the rules table.</summary>
    public IReadOnlyList<OptionItem> OperatorChoices => ContourOptionCatalog.Operators;

    /// <summary>The chosen element source.</summary>
    [ObservableProperty] private OptionItem? _selectedSource;

    /// <summary>The chosen offset direction.</summary>
    [ObservableProperty] private OptionItem? _selectedDirection;

    /// <summary>The chosen offset mode.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDistanceEnabled))]
    private OptionItem? _selectedMode;

    /// <summary>The chosen wall type of the new contour.</summary>
    [ObservableProperty] private ContourWallTypeOption? _selectedWallType;

    /// <summary>The offset distance from the source wall axis, in millimetres.</summary>
    [ObservableProperty]
    private string _distanceText =
        WallByFaceConstants.DefaultContourDistanceMillimeters.ToString(CultureInfo.CurrentCulture);

    /// <summary>Whether a run is queued or executing; blocks both run commands.</summary>
    [ObservableProperty] private bool _isBusy;

    /// <summary>Whether the distance field applies: the flush mode takes the distance from the thicknesses.</summary>
    public bool IsDistanceEnabled =>
        (SelectedMode?.Value ?? WallByFaceConstants.DefaultContourMode) != (int)OffsetMode.Flush;

    /// <summary>
    ///     Binds the tab to the window's document and applies the stored contour setup. Called from the
    ///     command context, so the synchronous catalog reads are allowed. A reopen on the same document
    ///     refreshes the type list but keeps the live filter: it is the user's current work.
    /// </summary>
    /// <param name="uiApplication">The UI application of the window's document.</param>
    /// <param name="settings">The settings stored by the plugin's tabs.</param>
    public void Initialize(UIApplication uiApplication, AppSettings settings)
    {
        _uiApplication = uiApplication;
        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null) return;

        var documentKey = DocumentIdentity.Key(document);
        var documentChanged = !string.Equals(_documentKey, documentKey, StringComparison.Ordinal);
        _document = document;
        _documentKey = documentKey;

        if (documentChanged)
        {
            LoadCatalogs(document);
            ApplySettings(settings, document);
        }
        else
        {
            RefreshWallTypes(document);
        }
    }

    /// <summary>Stores the live tab state into the settings object.</summary>
    /// <param name="settings">The settings to fill.</param>
    public void ApplyTo(AppSettings settings)
    {
        // A tab that was never bound to a document has no catalogs and no live setup: saving it would
        // overwrite the stored filter, the wall type and the offset with the XAML defaults.
        if (_document is null) return;

        ContourFilterDefinitionFactory.ApplyToSettings(BuildFilter(), settings);

        settings.ContourScope = SelectedSource?.Value ?? WallByFaceConstants.DefaultContourScope;
        settings.ContourDirection = SelectedDirection?.Value ?? WallByFaceConstants.DefaultContourDirection;
        settings.ContourMode = SelectedMode?.Value ?? WallByFaceConstants.DefaultContourMode;
        settings.ContourDistanceMillimeters = ParseDistance(
            DistanceText,
            WallByFaceConstants.DefaultContourDistanceMillimeters);
        settings.ContourWallTypeId = SelectedWallType?.Id ?? 0;
    }

    /// <summary>
    ///     Applies a saved preset to the contour form. A preset is a snapshot of the whole window, so
    ///     the contour tab restores its own part of it. A tab that was never bound to a document has no
    ///     wall type catalog yet: such a preset is applied on the next window open.
    /// </summary>
    /// <param name="settings">The saved run configuration.</param>
    public void ApplyPreset(AppSettings settings)
    {
        if (settings is null) return;

        var document = _document;
        if (document is null) return;

        ApplySettings(settings, document);
    }

    partial void OnIsBusyChanged(bool value)
    {
        ScanCommand.NotifyCanExecuteChanged();
        BuildCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Checks the contour of the selected walls; the model is not changed.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Scan() => Run(build: false);

    /// <summary>Checks the contour and creates the offset wall contour in one transaction.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Build() => Run(build: true);

    /// <summary>Blocks both run commands while a run is queued or executing.</summary>
    private bool CanRun() => !IsBusy;

    /// <summary>Adds an empty filter rule.</summary>
    [RelayCommand]
    private void AddRule() =>
        Rules.Add(new ContourRuleRowViewModel(string.Empty, (int)ParameterRuleOperator.Equals, string.Empty));

    /// <summary>Removes the given filter rule (the row button passes the row).</summary>
    /// <param name="row">The rule to remove.</param>
    [RelayCommand]
    private void RemoveRule(ContourRuleRowViewModel? row)
    {
        if (row is not null) Rules.Remove(row);
    }

    /// <summary>Re-filters the category list when the search text changes.</summary>
    partial void OnCategorySearchTextChanged(string value) => _categoriesView.Refresh();

    /// <summary>
    ///     Runs the check or the build: validates and normalizes the live setup on the UI thread,
    ///     persists it, then posts the run to the Revit thread under the progress window. The rows go to
    ///     the window's shared results tab; the status line is updated on the UI thread.
    /// </summary>
    private void Run(bool build)
    {
        var uiApplication = _uiApplication;
        if (uiApplication?.ActiveUIDocument is null)
        {
            SetStatus("Откройте проект Revit, чтобы найти стены.", StatusMessageType.Error);
            return;
        }

        if (!TryBuildRequest(out var request)) return;

        SaveSettings();

        IsBusy = true;
        SetStatus(
            build ? "Построение контура стен…" : "Поиск стен и проверка контура…",
            StatusMessageType.Info);
        _progress.Show(build ? "Построение контура стен" : "Проверка контура стен", uiApplication.MainWindowHandle);

        _revit.Post(() =>
        {
            try
            {
                // The document is re-read on the Revit thread: the active document may have changed
                // while the action was queued. The run must stay in the document the setup was read
                // from: the wall type id and the filter catalogs belong to that document.
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() =>
                        SetStatus("Документ закрыт — прогон отменён.", StatusMessageType.Error));
                    return;
                }

                var documentKey = DocumentIdentity.Key(document);
                if (_documentKey is not null && !string.Equals(_documentKey, documentKey, StringComparison.Ordinal))
                {
                    _dispatcher.InvokeIfNeeded(() =>
                        SetStatus(
                            "Документ сменился — закройте и откройте окно плагина в нужном документе.",
                            StatusMessageType.Error));
                    return;
                }

                var snapshot = build ? _build.Build(uiApplication, request) : _build.Scan(uiApplication, request);

                _dispatcher.InvokeIfNeeded(() =>
                {
                    // Both runs feed the window's shared results tab: the user reads the wall status of
                    // a check and the ids of the created contour walls of a build in the same table.
                    var rows = MapRows(snapshot);
                    _resultsTab.ShowRows(rows, snapshot.Summary, snapshot.DocumentKey);
                    _resultsTab.Attach(uiApplication);

                    var isError = snapshot.ErrorCount > 0 || (build && snapshot.BuiltCount == 0);
                    SetStatus(snapshot.Summary, isError ? StatusMessageType.Error : StatusMessageType.Info);

                    // A build that created walls switches the window to «Результаты»: the user came for
                    // the table. A check only fills the table and keeps the setup in front.
                    if (build && rows.Any(row => row.Status == BuildStatus.Built))
                        RunCompleted?.Invoke(snapshot.DocumentKey);
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "WallByFace: не удалось выполнить операцию «Контур стен».");
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus("Не удалось выполнить: " + exception.Message, StatusMessageType.Error));
            }
            finally
            {
                // Strictly after the model work and the UI update: a modal dialog must not appear over
                // a progress window stuck at 100 %, and a run must never leave the window open.
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    /// <summary>
    ///     Maps the contour rows into the rows of the window's shared results table. The source wall is
    ///     the row element, the source wall type is its name, the contour wall type is its type and the
    ///     created contour wall is the created id; the columns the contour does not use stay empty.
    /// </summary>
    private static List<BuildRow> MapRows(RunSnapshot snapshot)
    {
        var rows = new List<BuildRow>(snapshot.Rows.Count);
        foreach (var run in snapshot.Rows)
        {
            var row = new BuildRow(
                run.SourceWallId,
                "Стены",
                run.SourceTypeName,
                string.Empty,
                run.WallTypeName,
                run.LevelName)
            {
                Status = run.Status,
                LengthMeters = run.LengthMeters,
                Message = run.Message
            };

            if (run.CreatedWallId > 0) row.CreatedIds.Add(run.CreatedWallId);
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>
    ///     Validates the live setup and builds the run request from it. The filter is the same shape as
    ///     in the «Настройка» tab of the plugin: the checked categories and the parameter rules combined
    ///     with AND.
    /// </summary>
    private bool TryBuildRequest(out RunRequest request)
    {
        request = default!;

        var filter = BuildFilter();
        if (filter.CategoryKeys.Count == 0)
        {
            SetStatus("Выберите хотя бы одну категорию стен.", StatusMessageType.Error);
            return false;
        }

        if (Rules.Any(rule => string.IsNullOrWhiteSpace(rule.ParameterName)))
        {
            SetStatus("У каждого правила должен быть параметр.", StatusMessageType.Error);
            return false;
        }

        if (SelectedWallType is null)
        {
            SetStatus(
                WallTypes.Count == 0
                    ? "В документе нет базовых типов стен — создайте типоразмер стены в Revit."
                    : "Выберите типоразмер стены для нового контура.",
                StatusMessageType.Error);
            return false;
        }

        var mode = SelectedMode?.Value ?? WallByFaceConstants.DefaultContourMode;
        var distance = ParseDistance(DistanceText, WallByFaceConstants.DefaultContourDistanceMillimeters);
        if (mode != (int)OffsetMode.Flush
            && (!TryParseNumber(DistanceText, out var typedDistance)
                || typedDistance <= 0
                || typedDistance > MaximumDistanceMillimeters))
        {
            SetStatus(
                "Для смещения «От оси стены» укажите расстояние от оси больше нуля, мм.",
                StatusMessageType.Error);
            return false;
        }

        var scope = (SourceScope)(SelectedSource?.Value ?? WallByFaceConstants.DefaultContourScope);
        var direction = (OffsetDirection)(SelectedDirection?.Value ?? WallByFaceConstants.DefaultContourDirection);
        request = new RunRequest(filter, scope, direction, (OffsetMode)mode, distance, SelectedWallType.Id);
        return true;
    }

    /// <summary>Collects the live filter of the form.</summary>
    private ElementFilterDefinition BuildFilter()
    {
        var categoryKeys = Categories
            .Where(category => category.IsSelected)
            .Select(category => category.Key)
            .ToList();

        var rules = Rules
            .Where(rule => !string.IsNullOrWhiteSpace(rule.ParameterName))
            .Select(rule => new ParameterEqualityRule(
                rule.ParameterName.Trim(),
                rule.Value?.Trim() ?? string.Empty,
                (ParameterRuleOperator)rule.OperatorValue))
            .ToList();

        return new ElementFilterDefinition(categoryKeys, rules, ElementFilterLogic.And);
    }

    /// <summary>
    ///     Persists the live setup before a run. Best effort: an unwritable settings file must not block
    ///     the run the user asked for. The file is loaded first, so the settings of the other tabs, the
    ///     window geometry and the column widths survive.
    /// </summary>
    private void SaveSettings()
    {
        try
        {
            var settings = _store.Load();
            ApplyTo(settings);
            _store.Save(settings);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "WallByFace: не удалось сохранить настройки «Контур стен».");
        }
    }

    /// <summary>Reads the categories and the wall types of the document.</summary>
    private void LoadCatalogs(Document document)
    {
        _suppressParameterNamesRefresh = true;
        try
        {
            Categories.Clear();
            foreach (var option in _catalog.ListCategories(document))
            {
                var item = new ContourCategoryItemViewModel(option, isSelected: false);
                item.SelectionChanged += OnCategorySelectionChanged;
                Categories.Add(item);
            }

            WallTypes.Clear();
            foreach (var option in _catalog.ListWallTypes(document)) WallTypes.Add(option);
            SelectedWallType = WallTypes.FirstOrDefault();
        }
        finally
        {
            _suppressParameterNamesRefresh = false;
        }

        ReloadParameterNames(document);
    }

    /// <summary>
    ///     Rereads the wall types of the same document, keeping the user's choice when it still exists.
    ///     A reopened window must not show the types of the previous model state.
    /// </summary>
    private void RefreshWallTypes(Document document)
    {
        var wallTypeId = SelectedWallType?.Id ?? 0;

        WallTypes.Clear();
        foreach (var option in _catalog.ListWallTypes(document)) WallTypes.Add(option);
        SelectedWallType = WallTypes.FirstOrDefault(type => type.Id == wallTypeId) ?? WallTypes.FirstOrDefault();
    }

    /// <summary>Applies the stored contour setup to the live tab form.</summary>
    private void ApplySettings(AppSettings settings, Document document)
    {
        var filter = ContourFilterDefinitionFactory.FromSettings(settings);

        // A first run has no categories stored: preselect the walls, the contour always starts there.
        var defaultCategoryKey = filter.CategoryKeys.Count == 0
            ? WallByFaceConstants.DefaultContourCategoryKey
            : null;

        _suppressParameterNamesRefresh = true;
        try
        {
            foreach (var category in Categories)
            {
                category.IsSelected = defaultCategoryKey is not null
                    ? string.Equals(category.Key, defaultCategoryKey, StringComparison.OrdinalIgnoreCase)
                    : filter.CategoryKeys.Any(key => string.Equals(key, category.Key, StringComparison.OrdinalIgnoreCase));
            }
        }
        finally
        {
            _suppressParameterNamesRefresh = false;
        }

        Rules.Clear();
        foreach (var rule in filter.Rules)
            Rules.Add(new ContourRuleRowViewModel(rule.ParameterName, (int)rule.Operator, rule.Value));

        SelectedSource = FindOption(ContourOptionCatalog.Sources, settings.ContourScope)
                         ?? FindOption(ContourOptionCatalog.Sources, WallByFaceConstants.DefaultContourScope)
                         ?? ContourOptionCatalog.Sources[0];
        SelectedDirection = FindOption(ContourOptionCatalog.Directions, settings.ContourDirection)
                            ?? FindOption(ContourOptionCatalog.Directions, WallByFaceConstants.DefaultContourDirection)
                            ?? ContourOptionCatalog.Directions[0];
        SelectedMode = FindOption(ContourOptionCatalog.Modes, settings.ContourMode)
                       ?? FindOption(ContourOptionCatalog.Modes, WallByFaceConstants.DefaultContourMode)
                       ?? ContourOptionCatalog.Modes[0];

        SelectedWallType = WallTypes.FirstOrDefault(type => type.Id == settings.ContourWallTypeId) ?? SelectedWallType;

        var distance = settings.ContourDistanceMillimeters;
        if (double.IsNaN(distance) || double.IsInfinity(distance) || distance < 0)
            distance = WallByFaceConstants.DefaultContourDistanceMillimeters;
        if (distance > MaximumDistanceMillimeters) distance = MaximumDistanceMillimeters;
        DistanceText = distance.ToString(CultureInfo.CurrentCulture);

        ReloadParameterNames(document);
    }

    /// <summary>
    ///     Fills the parameter suggestions for the checked categories. The read happens in the API
    ///     context of <see cref="Initialize" />: the pseudo parameters are always suggested, the real
    ///     ones are sampled from the elements of the checked categories.
    /// </summary>
    private void ReloadParameterNames(Document document)
    {
        ParameterNames.Clear();
        foreach (var name in _catalog.ListParameterNames(document, SelectedCategoryKeys())) ParameterNames.Add(name);
    }

    /// <summary>
    ///     The parameter suggestions depend on the checked categories, so a category change queues a
    ///     read. The read is posted to the Revit thread — a checkbox callback runs outside the API
    ///     context — and its number drops the result of a read the user has already changed.
    /// </summary>
    private void OnCategorySelectionChanged()
    {
        if (_suppressParameterNamesRefresh) return;

        var document = _document;
        if (document is null) return;

        var request = ++_parameterNamesRequest;
        var categoryKeys = SelectedCategoryKeys();
        _revit.Post(() =>
        {
            try
            {
                var names = _catalog.ListParameterNames(document, categoryKeys);
                _dispatcher.InvokeIfNeeded(() =>
                {
                    if (request != _parameterNamesRequest) return;

                    ParameterNames.Clear();
                    foreach (var name in names) ParameterNames.Add(name);
                });
            }
            catch (Exception exception)
            {
                // The suggestions are optional: the editable combo box still accepts a typed name.
                _logger.LogWarning(exception, "WallByFace: не удалось прочитать имена параметров контура.");
            }
        });
    }

    /// <summary>Keeps the category whose localized name contains the search text; an empty search shows every category.</summary>
    private bool FilterCategory(object item)
    {
        if (item is not ContourCategoryItemViewModel category) return false;

        var search = CategorySearchText?.Trim();
        if (string.IsNullOrEmpty(search)) return true;

        return category.DisplayName.Contains(search, StringComparison.CurrentCultureIgnoreCase);
    }

    private List<string> SelectedCategoryKeys() =>
        Categories.Where(category => category.IsSelected).Select(category => category.Key).ToList();

    private static OptionItem? FindOption(IReadOnlyList<OptionItem> options, int value)
    {
        foreach (var option in options)
        {
            if (option.Value == value) return option;
        }

        return null;
    }

    private static double ParseDistance(string text, double fallback)
    {
        if (!TryParseNumber(text, out var value)) return fallback;

        return Math.Min(Math.Max(value, 0), MaximumDistanceMillimeters);
    }

    /// <summary>
    ///     Parses a number typed by the user: the current culture first, the invariant one as a
    ///     fallback, so a decimal separator of either convention is accepted. A non-finite value (NaN
    ///     or infinity) is rejected: it would reach the offset request and fail there.
    /// </summary>
    private static bool TryParseNumber(string text, out double value)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
            || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            if (!double.IsNaN(value) && !double.IsInfinity(value)) return true;
        }

        value = 0;
        return false;
    }
}
