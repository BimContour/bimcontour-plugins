using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.AssignerClass.Views;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     The category-exclusion half of the «Выбор» tab: the categories whose elements are not sent to
///     the AI (the plugin marks their types with the stub code «999» right on collection), the label
///     that lists them above the table and the picker that edits the list.
/// </summary>
public sealed partial class SelectionTabViewModel
{
    private const string ExcludedCategoriesTitle = "Категории-исключения (код 999)";

    private const string ExcludedCategoriesPrompt =
        "Отметьте категории, элементы которых не отправляются в ИИ: при сборе им сразу записывается код 999.";

    private readonly List<CategoryOptionViewModel> _allCategories = new();
    private readonly Dictionary<string, string> _categoryByName = new(StringComparer.Ordinal);

    /// <summary>The excluded categories with their localized names, as shown above the table.</summary>
    [ObservableProperty] private string _excludedCategoriesText = string.Empty;

    /// <summary>
    ///     Reads the document's categories for the picker and refreshes the exclusion label. Called on
    ///     the Revit thread: the window opens from the external command.
    /// </summary>
    private void LoadCategories(Document? document) => ApplyCatalog(
        CategoryCatalog.ReadModelCategories(document),
        CategoryCatalog.ReadLabels(document));

    /// <summary>
    ///     The categories the user excluded from the AI, normalized from the settings. The collection
    ///     pass uses the same list for the snapshot filter and for the stub-code write.
    /// </summary>
    private List<string> LoadExcludedCategories() =>
        ExcludedCategoryNames.Normalize(_settings.Load().ExcludedCategories);

    /// <summary>
    ///     Re-reads the categories on the Revit thread when the window was opened without a document,
    ///     then opens the picker on the UI thread.
    /// </summary>
    private void ReloadCategoriesAndShowDialog()
    {
        var uiApplication = _uiApplication;
        if (uiApplication?.ActiveUIDocument is null)
        {
            SetStatus("Откройте документ, чтобы выбрать категории.", StatusMessageType.Error);
            return;
        }

        SetStatus("Чтение категорий документа…", StatusMessageType.Info);
        _revit.Post(() =>
        {
            List<(string BicName, string DisplayName)> categories;
            Dictionary<string, string> labels;
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                categories = CategoryCatalog.ReadModelCategories(document);
                labels = CategoryCatalog.ReadLabels(document);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "AssignerClass: не удалось прочитать категории документа.");
                _dispatcher.InvokeIfNeeded(() => SetStatus(
                    $"Не удалось прочитать категории: {exception.Message}", StatusMessageType.Error));
                return;
            }

            _dispatcher.InvokeIfNeeded(() =>
            {
                ApplyCatalog(categories, labels);

                if (_allCategories.Count == 0)
                {
                    SetStatus("В документе нет категорий для выбора.", StatusMessageType.Error);
                    return;
                }

                ShowExcludedCategoriesDialog();
            });
        });
    }

    private void ApplyCatalog(
        IReadOnlyList<(string BicName, string DisplayName)> modelCategories,
        IReadOnlyDictionary<string, string> labels)
    {
        _categoryByName.Clear();
        foreach (var pair in labels) _categoryByName[pair.Key] = pair.Value;

        _allCategories.Clear();
        foreach (var pair in modelCategories)
        {
            _allCategories.Add(new CategoryOptionViewModel(pair.BicName, pair.DisplayName));
            _categoryByName[pair.BicName] = pair.DisplayName;
        }

        // The auxiliary defaults are not model categories (sheets and detail items), so the picker
        // would have no option to uncheck them: every configured or default name becomes an option
        // as well, so a name saved for another document can still be removed.
        foreach (var name in AppSettings.DefaultExcludedCategories.Concat(LoadExcludedCategories()))
        {
            if (_allCategories.Any(option => string.Equals(option.BicName, name, StringComparison.Ordinal)))
                continue;

            if (!_categoryByName.TryGetValue(name, out var label))
                label = ExcludedCategoryNames.LabelOf(name) ?? name;

            _allCategories.Add(new CategoryOptionViewModel(name, label));
        }

        RefreshExcludedCategoriesText();
    }

    [RelayCommand]
    private void EditExcludedCategories()
    {
        if (_allCategories.Count == 0)
        {
            ReloadCategoriesAndShowDialog();
            return;
        }

        ShowExcludedCategoriesDialog();
    }

    private void ShowExcludedCategoriesDialog()
    {
        var current = LoadExcludedCategories();
        var picked = CategoriesDialog.Pick(
            WindowLocator.FindOwner(),
            _allCategories,
            current,
            ExcludedCategoriesTitle,
            ExcludedCategoriesPrompt);

        if (picked.SequenceEqual(current, StringComparer.Ordinal)) return;

        var settings = _settings.Load();
        settings.ExcludedCategories = picked.ToList();
        _settings.Save(settings);
        RefreshExcludedCategoriesText();

        SetStatus(
            picked.Count == 0
                ? "Категории-исключения сняты: классифицируются все категории."
                : $"Категорий-исключений: {picked.Count}. Соберите элементы заново, чтобы применить.",
            StatusMessageType.Info);
    }

    private void RefreshExcludedCategoriesText()
    {
        var names = LoadExcludedCategories();
        ExcludedCategoriesText = names.Count == 0
            ? "нет — классифицируются все категории"
            : string.Join(", ", names.Select(DisplayNameOf));
    }

    private string DisplayNameOf(string bicName) =>
        _categoryByName.TryGetValue(bicName, out var label)
            ? label
            : ExcludedCategoryNames.LabelOf(bicName) ?? bicName;
}
