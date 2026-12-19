using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.ElementVolume.Core.Settings;
using BimContour.Revit.ElementVolume.Localization;
using BimContour.Revit.ElementVolume.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementVolume.ViewModels;

/// <summary>
///     Represents the «Настройки» tab: the categories, the parameter to fill, the project parameter
///     creation option and the material exclusions. The values are persisted in the plugin settings
///     when the user presses «Сохранить» and, best-effort, before every run.
/// </summary>
public sealed partial class SettingsTabViewModel : StatusViewModelBase
{
    private readonly ElementVolumeService _service;
    private readonly JsonSettingsStore<AppSettings> _settingsStore;
    private readonly ILogger<SettingsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    [ObservableProperty] private string _parameterName = ElementVolumeSettings.DefaultParameterName;
    [ObservableProperty] private bool _createProjectParameter = ElementVolumeSettings.DefaultCreateProjectParameter;
    [ObservableProperty] private string _excludedMaterials = ElementVolumeSettings.DefaultExcludedMaterials;

    /// <summary>Creates the tab.</summary>
    public SettingsTabViewModel(
        ElementVolumeService service,
        JsonSettingsStore<AppSettings> settingsStore,
        ILogger<SettingsTabViewModel> logger)
    {
        _service = service;
        _settingsStore = settingsStore;
        _logger = logger;
    }

    /// <summary>The model categories of the open document, with their checkboxes.</summary>
    public ObservableCollection<CategoryOptionViewModel> Categories { get; } = new();

    /// <summary>The summary shown above the category list.</summary>
    public string SelectedCategoriesSummary => string.Format(
        CultureInfo.InvariantCulture,
        ElementVolumeText.SelectedCategoriesFormatText,
        Categories.Count(category => category.IsIncluded));

    /// <summary>
    ///     Fills the form from the stored settings and the active document. Runs on the UI thread
    ///     inside the command's API context: the category catalog is read from the document and the
    ///     form is updated through the dispatcher.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Initialize(UIApplication uiApplication)
    {
        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null)
        {
            _dispatcher.InvokeIfNeeded(() =>
            {
                Categories.Clear();
                OnPropertyChanged(nameof(SelectedCategoriesSummary));
                SetStatus(ElementVolumeText.NoDocumentForSettingsText, StatusMessageType.Error);
            });
            return;
        }

        try
        {
            var settings = _settingsStore.Load();
            var categories = _service.ListCategories(document);
            var storedIds = settings.CategoryIds is null ? null : new HashSet<long>(settings.CategoryIds);
            var defaultIds = storedIds is null ? new HashSet<long>(_service.ListDefaultCategoryIds(document)) : null;
            MigrateCategorySelection(settings, categories, storedIds);

            _dispatcher.InvokeIfNeeded(() =>
            {
                Categories.Clear();
                foreach (var category in categories)
                {
                    var isIncluded = storedIds is not null
                        ? storedIds.Contains(category.Id)
                        : defaultIds!.Contains(category.Id);
                    var option = new CategoryOptionViewModel(category.Id, category.Name, isIncluded);
                    option.PropertyChanged += OnCategoryPropertyChanged;
                    Categories.Add(option);
                }

                ParameterName = settings.ParameterName;
                CreateProjectParameter = settings.CreateProjectParameter;
                ExcludedMaterials = settings.ExcludedMaterials;

                OnPropertyChanged(nameof(SelectedCategoriesSummary));
                SetStatus(string.Empty, StatusMessageType.Info);
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ElementVolume: не удалось загрузить настройки.");
            _dispatcher.InvokeIfNeeded(() => SetStatus(
                string.Format(CultureInfo.InvariantCulture, ElementVolumeText.SettingsLoadFailedText, exception.Message),
                StatusMessageType.Error));
        }
    }

    /// <summary>
    ///     The error text when the form cannot produce a run, or <see langword="null" /> when the
    ///     settings are complete. Call on the UI thread.
    /// </summary>
    public string? Validate()
    {
        if (Categories.Count == 0 || Categories.All(category => !category.IsIncluded))
            return ElementVolumeText.NoCategoriesSelectedText;

        return ToSettings().Validate() == ElementVolumeSettingsError.EmptyParameterName
            ? ElementVolumeText.EmptyParameterNameText
            : null;
    }

    /// <summary>The form's live state as portable settings. Call on the UI thread.</summary>
    public ElementVolumeSettings ToSettings() => new(
        ParameterName,
        ExcludedMaterials,
        CreateProjectParameter);

    /// <summary>The element ids of the checked categories. Call on the UI thread.</summary>
    public IReadOnlyList<long> SelectedCategoryIds => Categories
        .Where(category => category.IsIncluded)
        .Select(category => category.Id)
        .ToList();

    /// <summary>
    ///     Persists the form into the plugin settings and reports the outcome in the status line.
    /// </summary>
    [RelayCommand]
    private void Save()
    {
        try
        {
            SaveToStore();
            SetStatus(ElementVolumeText.SettingsSavedText, StatusMessageType.Info);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ElementVolume: не удалось сохранить настройки.");
            SetStatus(
                string.Format(CultureInfo.InvariantCulture, ElementVolumeText.SettingsSaveFailedText, exception.Message),
                StatusMessageType.Error);
        }
    }

    /// <summary>
    ///     Persists the form silently — the run calls it before every calculation and write, so the
    ///     last used configuration survives even when the user never pressed «Сохранить». A storage
    ///     failure is logged and does not block the run.
    /// </summary>
    public void PersistBeforeRun()
    {
        try
        {
            SaveToStore();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "ElementVolume: не удалось сохранить настройки перед запуском.");
        }
    }

    /// <summary>Writes the live form into the settings file. Call on the UI thread.</summary>
    private void SaveToStore()
    {
        var settings = _settingsStore.Load();
        settings.CategoryIds = SelectedCategoryIds.ToList();
        settings.ParameterName = ParameterName;
        settings.CreateProjectParameter = CreateProjectParameter;
        settings.ExcludedMaterials = ExcludedMaterials;

        _settingsStore.Save(settings);
    }

    private void OnCategoryPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(CategoryOptionViewModel.IsIncluded))
            OnPropertyChanged(nameof(SelectedCategoriesSummary));
    }

    /// <summary>
    ///     One-time migration of a selection saved before the catalog gained subcategories: a checked
    ///     parent category («Лестницы») also checks the subcategories that were not offered then
    ///     («Марши», «Площадки»). A selection that already knows the current catalog is left alone, so
    ///     a subcategory the user unchecks stays unchecked. The migrated selection is persisted right
    ///     away — the version must stick even if the window is closed without «Сохранить».
    /// </summary>
    private void MigrateCategorySelection(
        AppSettings settings,
        IReadOnlyList<ElementVolumeCategory> categories,
        HashSet<long>? storedIds)
    {
        if (storedIds is null) return;
        if (settings.CategoryCatalogVersion >= AppSettings.CurrentCategoryCatalogVersion) return;

        // Документ без подкатегорий (например, семейный) миграцию не «съедает»: версия поднимется
        // только там, где каталог действительно содержит подкатегории.
        var subcategories = categories.Where(category => category.ParentId != 0).ToList();
        if (subcategories.Count == 0) return;

        foreach (var category in subcategories)
        {
            if (!storedIds.Contains(category.ParentId)) continue;
            storedIds.Add(category.Id);
        }

        settings.CategoryIds = storedIds.ToList();
        settings.CategoryCatalogVersion = AppSettings.CurrentCategoryCatalogVersion;

        try
        {
            _settingsStore.Save(settings);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "ElementVolume: не удалось сохранить миграцию выбора категорий.");
        }
    }
}
