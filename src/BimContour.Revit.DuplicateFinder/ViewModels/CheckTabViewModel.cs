using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.DuplicateFinder.Core.Detection;
using BimContour.Revit.DuplicateFinder.Core.Summary;
using BimContour.Revit.DuplicateFinder.Services;
using BimContour.Revit.DuplicateFinder.Views;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.DuplicateFinder.ViewModels;

/// <summary>
///     Represents the «Проверка» tab: the checked categories, the tolerance, the same-host rule, the
///     classification code and the scan itself. Every Revit read runs through
///     <see cref="RevitTaskExecutor" />; the results return to the UI through the dispatcher.
/// </summary>
public sealed partial class CheckTabViewModel : ObservableObject
{
    private const string NoDocumentMessage = "Откройте документ, чтобы выполнить проверку.";
    private const string NoDocumentCategoriesMessage = "Откройте документ, чтобы выбрать категории.";
    private const string NoCategoriesSummaryMessage = "Категории не выбраны";
    private const string CategoriesLoadingMessage = "Категории ещё загружаются…";
    private const string CatalogNotReadyMessage = "Список категорий ещё загружается — повторите через секунду.";
    private const string NoCategoriesMessage = "Категории не выбраны — отметьте хотя бы одну категорию.";
    private const string NothingToCheckMessage = "Элементов в выбранных категориях нет — проверять нечего.";

    private readonly DuplicateScanner _scanner;
    private readonly ResultsTabViewModel _results;
    private readonly RevitTaskExecutor _revit;
    private readonly CategoryCatalog _catalog;
    private readonly ILogger<CheckTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private IReadOnlyList<string>? _settingsCategoryNames;
    private IReadOnlyList<string> _recommendedNames = Array.Empty<string>();
    private string? _catalogDocumentKey;
    private bool _isLoadPending;

    [ObservableProperty] private double _toleranceMm = DuplicateFinderConstants.DefaultToleranceMm;
    [ObservableProperty] private bool _sameHostWallOnly = true;
    [ObservableProperty] private string _codeParameterName = DuplicateFinderConstants.DefaultCodeParameterName;
    [ObservableProperty] private bool _detectNestedByCode = true;
    [ObservableProperty] private bool _preferFilledCodeAsPrimary = DuplicateFinderConstants.DefaultPreferFilledCodeAsPrimary;
    [ObservableProperty] private string _excludedCodes = DuplicateFinderConstants.DefaultExcludedCodes;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isError;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isCatalogReady;

    /// <summary>Creates the tab view model.</summary>
    public CheckTabViewModel(
        DuplicateScanner scanner,
        ResultsTabViewModel results,
        RevitTaskExecutor revit,
        CategoryCatalog catalog,
        ILogger<CheckTabViewModel> logger)
    {
        _scanner = scanner;
        _results = results;
        _revit = revit;
        _catalog = catalog;
        _logger = logger;
    }

    /// <summary>Raised on the UI thread after a scan has filled the results table.</summary>
    public event Action<string>? RunCompleted;

    /// <summary>The model categories of the active document; the checked ones are scanned.</summary>
    public ObservableCollection<CategoryCheckItem> Categories { get; } = new();

    /// <summary>
    ///     The choice next to the picker button: nothing checked, the recommended set, or how many of
    ///     the document's categories are checked.
    /// </summary>
    public string CategoriesSummary
    {
        get
        {
            if (Categories.Count == 0)
            {
                if (_isLoadPending) return CategoriesLoadingMessage;
                return IsCatalogReady ? NoCategoriesSummaryMessage : NoDocumentCategoriesMessage;
            }

            var selectedNames = SelectedNames();
            if (selectedNames.Count == 0) return NoCategoriesSummaryMessage;

            return IsRecommendedSelection(selectedNames)
                ? $"Проверяются рекомендуемые категории ({selectedNames.Count})"
                : $"Выбрано категорий: {selectedNames.Count} из {Categories.Count}";
        }
    }

    /// <summary>
    ///     Keeps the UI application the scan runs against and loads the document's category catalog;
    ///     called on every window open. The catalog is read on the Revit thread through
    ///     <see cref="RevitTaskExecutor" />, the checkboxes are filled on the UI thread.
    /// </summary>
    public void Attach(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;
        LoadCategories();
    }

    /// <summary>
    ///     Re-reads the document's category catalog for the document that is active now; called when
    ///     the window sees another document. The checked categories are kept: names the new document
    ///     does not have are simply absent from the list.
    /// </summary>
    public void ReloadCategories()
    {
        // A load already in flight reads whichever document is active when it runs on the Revit
        // thread, so a reload requested right after it would only scan the same document twice.
        if (_isLoadPending) return;

        LoadCategories();
    }

    /// <summary>Restores the check parameters from the plugin settings.</summary>
    public void ApplySettings(AppSettings settings)
    {
        ToleranceMm = NormalizeTolerance(settings.ToleranceMm);
        SameHostWallOnly = settings.SameHostWallOnly;
        CodeParameterName = NormalizeCodeParameterName(settings.CodeParameterName);
        DetectNestedByCode = settings.DetectNestedByCode;
        PreferFilledCodeAsPrimary = settings.PreferFilledCodeAsPrimary;
        ExcludedCodes = settings.ExcludedCodes ?? DuplicateFinderConstants.DefaultExcludedCodes;

        // null in the settings means «the user has not chosen yet»: the recommended categories apply.
        // The stored choice seeds the live one only once — a document switch re-reads the settings,
        // but a choice made in this window is newer than the settings file.
        _settingsCategoryNames ??= settings.CheckCategories?.ToList();
        if (IsCatalogReady) ApplyCategorySelection();
    }

    /// <summary>Writes the check parameters into the plugin settings.</summary>
    public void ApplyTo(AppSettings settings)
    {
        settings.ToleranceMm = ToleranceMm;
        settings.SameHostWallOnly = SameHostWallOnly;
        settings.CodeParameterName = NormalizeCodeParameterName(CodeParameterName);
        settings.DetectNestedByCode = DetectNestedByCode;
        settings.PreferFilledCodeAsPrimary = PreferFilledCodeAsPrimary;
        settings.ExcludedCodes = ExcludedCodes ?? string.Empty;

        // Without a loaded catalog the checkboxes are unknown, not empty: a window closed with no
        // document open must not overwrite the stored choice with an empty list.
        settings.CheckCategories = IsCatalogReady ? SelectedNames() : _settingsCategoryNames?.ToList();
    }

    /// <summary>Clears the status of the previous document.</summary>
    public void ResetRun() => SetStatus(string.Empty, false);

    /// <summary>Updates the run status after duplicates were deleted from the results table.</summary>
    public void ApplyUpdatedReport(DuplicateReport report)
    {
        if (report is null) throw new ArgumentNullException(nameof(report));

        SetStatus(DuplicateSummaryText.Format(report), false);
    }

    private void LoadCategories()
    {
        var uiApplication = _uiApplication;
        if (uiApplication is null) return;

        _isLoadPending = true;
        IsCatalogReady = false;
        OnPropertyChanged(nameof(CategoriesSummary));

        _revit.Post(() =>
        {
            IReadOnlyList<CategoryOption> options;
            IReadOnlyList<string> recommendedNames;
            string? documentKey;

            try
            {
                // The window is modeless: the document is resolved inside the API call, so the
                // catalog is always read from the document that is active right now.
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        _isLoadPending = false;
                        _catalogDocumentKey = null;
                        _recommendedNames = Array.Empty<string>();
                        Categories.Clear();
                        IsCatalogReady = false;
                        OnPropertyChanged(nameof(CategoriesSummary));
                    });
                    return;
                }

                options = _catalog.ListCategories(document);
                recommendedNames = _catalog.RecommendedCategoryNames(document);
                documentKey = DocumentIdentity.Key(document);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "DuplicateFinder: не удалось загрузить каталог категорий.");
                _dispatcher.InvokeIfNeeded(() =>
                {
                    _isLoadPending = false;
                    IsCatalogReady = false;
                    SetStatus($"Не удалось загрузить категории: {exception.Message}", true);
                    OnPropertyChanged(nameof(CategoriesSummary));
                });
                return;
            }

            _dispatcher.InvokeIfNeeded(() => ApplyCatalog(options, recommendedNames, documentKey));
        });
    }

    private void ApplyCatalog(
        IReadOnlyList<CategoryOption> options,
        IReadOnlyList<string> recommendedNames,
        string? documentKey)
    {
        _isLoadPending = false;
        _catalogDocumentKey = documentKey;
        _recommendedNames = recommendedNames;

        Categories.Clear();
        foreach (var option in options) Categories.Add(new CategoryCheckItem(option));

        ApplyCategorySelection();
        IsCatalogReady = true;
        _logger.LogDebug(
            "DuplicateFinder: каталог категорий загружен ({CategoryCount} категорий, документ {DocumentKey}).",
            Categories.Count,
            _catalogDocumentKey);
    }

    /// <summary>Checks the categories of the current choice; null means «the recommended ones».</summary>
    private void ApplyCategorySelection()
    {
        var names = _settingsCategoryNames ?? _recommendedNames;
        var selected = new HashSet<string>(names, StringComparer.Ordinal);
        foreach (var category in Categories)
            category.IsSelected = selected.Contains(category.BuiltInName);

        OnPropertyChanged(nameof(CategoriesSummary));
    }

    private List<string> SelectedNames() => Categories
        .Where(category => category.IsSelected)
        .Select(category => category.BuiltInName)
        .ToList();

    private bool IsRecommendedSelection(IReadOnlyList<string> selectedNames)
    {
        var recommended = new HashSet<string>(_recommendedNames, StringComparer.Ordinal);
        if (recommended.Count == 0) return false;

        return new HashSet<string>(selectedNames, StringComparer.Ordinal).SetEquals(recommended);
    }

    private bool CanRun() => !IsBusy;

    [RelayCommand]
    private void SelectCategories()
    {
        if (!IsCatalogReady)
        {
            // A load is usually in flight right after the window opens; the button stays clickable
            // and explains the wait instead of doing nothing.
            SetStatus(CategoriesLoadingMessage, false);
            return;
        }

        var picked = CategoriesDialog.Pick(
            FindOwnerWindow(),
            "Категории для проверки",
            Categories.ToList(),
            SelectedNames());

        _settingsCategoryNames = picked.ToList();
        ApplyCategorySelection();
        SetStatus(string.Empty, false);
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void RunCheck()
    {
        if (IsBusy) return;

        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus(NoDocumentMessage, true);
            return;
        }

        if (!IsCatalogReady)
        {
            SetStatus(CatalogNotReadyMessage, false);
            return;
        }

        var selectedNames = SelectedNames();
        if (selectedNames.Count == 0)
        {
            SetStatus(NoCategoriesMessage, true);
            return;
        }

        var toleranceMm = NormalizeTolerance(ToleranceMm);
        ToleranceMm = toleranceMm;
        var sameHostWallOnly = SameHostWallOnly;
        var codeParameterName = NormalizeCodeParameterName(CodeParameterName);
        CodeParameterName = codeParameterName;
        var detectNestedByCode = DetectNestedByCode;
        var preferFilledCodeAsPrimary = PreferFilledCodeAsPrimary;
        var excludedCodes = ExcludedCodes ?? string.Empty;

        IsBusy = true;
        _revit.Post(() =>
        {
            DuplicateScanResult result;
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        IsBusy = false;
                        SetStatus(NoDocumentMessage, true);
                    });
                    return;
                }

                // The category list belongs to a document: another document silently lacks some of
                // the checked categories, so the check is restarted with a fresh catalog instead.
                if (!string.Equals(DocumentIdentity.Key(document), _catalogDocumentKey, StringComparison.Ordinal))
                {
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        IsBusy = false;
                        SetStatus(CatalogNotReadyMessage, false);
                        ReloadCategories();
                    });
                    return;
                }

                result = _scanner.Scan(
                    document,
                    toleranceMm,
                    sameHostWallOnly,
                    selectedNames,
                    codeParameterName,
                    detectNestedByCode,
                    excludedCodes,
                    preferFilledCodeAsPrimary);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "DuplicateFinder: проверка дублей не выполнена.");
                _dispatcher.InvokeIfNeeded(() =>
                {
                    IsBusy = false;
                    SetStatus($"Не удалось выполнить проверку: {exception.Message}", true);
                });
                return;
            }

            _dispatcher.InvokeIfNeeded(() =>
            {
                _results.ShowReport(result.Report, result.DocumentKey);
                IsBusy = false;

                var message = result.Report.ElementCount == 0 ? NothingToCheckMessage : DuplicateSummaryText.Format(result.Report);
                SetStatus(message, false);

                RunCompleted?.Invoke(result.DocumentKey);
            });
        });
    }

    /// <summary>
    ///     Finds the window to own a modal dialog: the plugin window the focused control belongs to,
    ///     or the active WPF window as a fallback.
    /// </summary>
    private static Window? FindOwnerWindow()
    {
        if (Keyboard.FocusedElement is DependencyObject focused
            && Window.GetWindow(focused) is { } window) return window;

        return Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive);
    }

    private static double NormalizeTolerance(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return DuplicateFinderConstants.DefaultToleranceMm;

        // Math.Clamp is not available on the .NET Framework target.
        return Math.Max(DuplicateFinderConstants.MinimumToleranceMm, Math.Min(DuplicateFinderConstants.MaximumToleranceMm, value));
    }

    private static string NormalizeCodeParameterName(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? DuplicateFinderConstants.DefaultCodeParameterName
            : (value ?? string.Empty).Trim();

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        IsError = isError;
    }

    partial void OnToleranceMmChanged(double value)
    {
        var normalized = NormalizeTolerance(value);
        if (normalized.Equals(value)) return;

        ToleranceMm = normalized;
    }

    partial void OnIsBusyChanged(bool value) => RunCheckCommand.NotifyCanExecuteChanged();
}
