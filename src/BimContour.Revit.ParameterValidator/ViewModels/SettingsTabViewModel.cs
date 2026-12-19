using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.ParameterValidator.Core.Models;
using BimContour.Revit.ParameterValidator.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.ParameterValidator.ViewModels;

/// <summary>
///     Represents the «Настройка» tab: the classifier table path and its summary, the code parameter name,
///     the placeholder codes, the detail components flag and the «Кроме категорий» list. The settings
///     are per document (Extensible Storage); the tab loads them when the window opens on a document
///     and the manager persists the live state on hide.
/// </summary>
public sealed partial class SettingsTabViewModel : StatusViewModelBase
{
    private const string DefaultCodeParameterName = "Код по классификатору";
    private const string DefaultPlaceholderCodes = ValidationSettings.DefaultPlaceholderCodes;

    private readonly ValidationService _validationService;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<SettingsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private string? _documentKey;

    [ObservableProperty] private string _tableFilePath = string.Empty;
    [ObservableProperty] private string _codeParameterName = DefaultCodeParameterName;
    [ObservableProperty] private string _placeholderCodes = DefaultPlaceholderCodes;
    [ObservableProperty] private bool _validateDetailComponents;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _hasTableSummary;
    [ObservableProperty] private string _tableSummary = string.Empty;
    [ObservableProperty] private bool _hasWarnings;

    public SettingsTabViewModel(
        ValidationService validationService,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        ILogger<SettingsTabViewModel> logger)
    {
        _validationService = validationService;
        _revit = revit;
        _progress = progress;
        _logger = logger;
    }

    /// <summary>The parameters with allowed-value lists, one line per parameter.</summary>
    public ObservableCollection<string> ParametersWithValues { get; } = new();

    /// <summary>The non-blocking warnings collected while reading the table.</summary>
    public ObservableCollection<string> TableWarnings { get; } = new();

    /// <summary>The model categories of the document; the checked ones are skipped by the analysis.</summary>
    public ObservableCollection<CategoryOptionViewModel> Categories { get; } = new();

    /// <summary>
    ///     The document key the current settings were loaded for; the manager and the analysis guard
    ///     against writing or applying them to another document.
    /// </summary>
    public string? DocumentKey => _documentKey;

    /// <summary>
    ///     Binds the tab to the active document and loads its stored settings. Runs inside the
    ///     command's API context. Reopening the window on the same document keeps the live state: the
    ///     manager's save is posted asynchronously, so an immediate reload could read the old values.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;

        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null)
        {
            _documentKey = null;
            _dispatcher.InvokeIfNeeded(ClearDocumentState);
            return;
        }

        var documentKey = DocumentIdentity.Key(document);
        if (string.Equals(_documentKey, documentKey, StringComparison.Ordinal)) return;

        try
        {
            var stored = new ValidationSettingsStore(document).Load();
            var excludedIds = new HashSet<long>(stored?.ExcludedCategoryIds ?? new List<long>());
            var categories = ListModelCategories(document, excludedIds);

            _dispatcher.InvokeIfNeeded(() => ApplyStoredSettings(stored, categories));
            _documentKey = documentKey;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ParameterValidator: не удалось загрузить настройки документа.");
            _dispatcher.InvokeIfNeeded(() =>
                SetStatus($"Не удалось загрузить настройки: {exception.Message}", StatusMessageType.Error));
        }
    }

    /// <summary>
    ///     The tab's live state as the document settings. Call on the UI thread. Returns
    ///     <see langword="null" /> while the settings are incomplete, so the manager skips the save.
    /// </summary>
    public ValidationSettings? BuildSettings()
    {
        var tablePath = TableFilePath.Trim();
        var parameterName = CodeParameterName.Trim();
        if (tablePath.Length == 0 || parameterName.Length == 0) return null;

        return new ValidationSettings
        {
            TableFilePath = tablePath,
            CodeParameterName = parameterName,
            PlaceholderCodes = PlaceholderCodes.Trim(),
            ValidateDetailComponents = ValidateDetailComponents,
            ExcludedCategoryIds = Categories
                .Where(category => category.IsExcluded)
                .Select(category => category.Id)
                .ToList()
        };
    }

    private void ApplyStoredSettings(ValidationSettings? stored, IReadOnlyList<CategoryOptionViewModel> categories)
    {
        TableFilePath = stored?.TableFilePath ?? string.Empty;
        CodeParameterName = string.IsNullOrWhiteSpace(stored?.CodeParameterName)
            ? DefaultCodeParameterName
            : stored!.CodeParameterName;
        PlaceholderCodes = stored?.PlaceholderCodes ?? DefaultPlaceholderCodes;
        ValidateDetailComponents = stored?.ValidateDetailComponents ?? false;

        Categories.Clear();
        foreach (var category in categories) Categories.Add(category);

        ResetTableSummary();
        SetStatus(string.Empty, StatusMessageType.Info);
    }

    private void ClearDocumentState()
    {
        TableFilePath = string.Empty;
        CodeParameterName = DefaultCodeParameterName;
        PlaceholderCodes = DefaultPlaceholderCodes;
        ValidateDetailComponents = false;
        Categories.Clear();
        ResetTableSummary();
        SetStatus("Откройте документ, чтобы настроить проверку.", StatusMessageType.Error);
    }

    private void ResetTableSummary()
    {
        HasTableSummary = false;
        TableSummary = string.Empty;
        ParametersWithValues.Clear();
        TableWarnings.Clear();
        HasWarnings = false;
    }

    /// <summary>
    ///     Lists the model categories present in the document, pre-flagging the stored exclusions.
    ///     The built-in noise categories are skipped: the validation service always excludes them.
    /// </summary>
    private static IReadOnlyList<CategoryOptionViewModel> ListModelCategories(
        Document document,
        ISet<long> excludedIds)
    {
        var modelCategoryIds = document.Settings.Categories
            .EnumerateValues()
            .Where(category => category.CategoryType == CategoryType.Model)
            .Select(category => category.Id)
            .ToList();
        if (modelCategoryIds.Count == 0) return Array.Empty<CategoryOptionViewModel>();

        var noiseIds = NoiseCategories.Ids(document);

        var presentIds = new HashSet<long>();
        foreach (var element in document.CollectElements()
                     .WherePasses(new ElementMulticategoryFilter(modelCategoryIds))
                     .Instances()
                     .ToElements())
        {
            if (element.Category is not null && !noiseIds.Contains(element.Category.Id))
                presentIds.Add(element.Category.Id.ToLong());
        }

        return document.Settings.Categories
            .EnumerateValues()
            .Where(category => category.CategoryType == CategoryType.Model && presentIds.Contains(category.Id.ToLong()))
            .Select(category => new CategoryOptionViewModel(
                category.Id.ToLong(),
                category.Name,
                excludedIds.Contains(category.Id.ToLong())))
            .OrderBy(category => category.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
