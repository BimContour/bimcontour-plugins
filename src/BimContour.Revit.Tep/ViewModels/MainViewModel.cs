using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Tep.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Tep.ViewModels;

/// <summary>
///     Represents the data and commands of the plugin window: the «Позиции», «Расчёт», «Результаты»,
///     «Источники» and «Настройки» tab view models, the shared instruction opener and the document the
///     window is bound to.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<MainViewModel> _logger;
    private readonly DocumentIdentityTracker _document = new();

    [ObservableProperty] private int _selectedTabIndex;

    /// <summary>Creates the main view model and wires the tabs together.</summary>
    /// <param name="catalogTab">The «Позиции» tab.</param>
    /// <param name="positionsTab">The «Расчёт» tab.</param>
    /// <param name="resultsTab">The «Результаты» tab.</param>
    /// <param name="sourcesTab">The «Источники» tab.</param>
    /// <param name="settingsTab">The «Настройки» tab.</param>
    /// <param name="store">The plugin settings store.</param>
    /// <param name="instruction">The shared instruction viewer.</param>
    /// <param name="logger">The plugin log.</param>
    public MainViewModel(
        TepCatalogTabViewModel catalogTab,
        TepPositionsTabViewModel positionsTab,
        TepResultsTabViewModel resultsTab,
        TepSourcesTabViewModel sourcesTab,
        TepSettingsTabViewModel settingsTab,
        JsonSettingsStore<AppSettings> store,
        InstructionManager instruction,
        ILogger<MainViewModel> logger)
        : base(instruction)
    {
        CatalogTab = catalogTab;
        PositionsTab = positionsTab;
        ResultsTab = resultsTab;
        SourcesTab = sourcesTab;
        SettingsTab = settingsTab;
        _store = store;
        _logger = logger;

        // A run belongs to the document of the window that started it; remembering it keeps the next
        // window open from mistaking the rows for another document's results and resetting them.
        PositionsTab.RunCompleted += OnRunCompleted;

        // Операции проверки в модели (построить/удалить/показать) присылают свои сообщения и подсчёт
        // элементов во вкладку «Результаты»: в строке состояния «Расчёта» остаётся короткая фраза.
        PositionsTab.CheckElementsOperationCompleted += ResultsTab.ShowOperation;

        // Выбор метода на вкладке «Позиции» сохраняется в настройках и применяется к отчёту: «Расчёт»
        // пересчитывается по снимку последнего прогона, поэтому повторно модель не читается.
        CatalogTab.AttachSettings(SettingsTab);
        CatalogTab.MethodSelectionChanged += OnMethodSelectionChanged;
    }

    /// <summary>The «Позиции» tab: the catalog of positions and their default methods.</summary>
    public TepCatalogTabViewModel CatalogTab { get; }

    /// <summary>The «Расчёт» tab.</summary>
    public TepPositionsTabViewModel PositionsTab { get; }

    /// <summary>The «Результаты» tab: check elements in the model and the messages of the last operation.</summary>
    public TepResultsTabViewModel ResultsTab { get; }

    /// <summary>The «Источники» tab.</summary>
    public TepSourcesTabViewModel SourcesTab { get; }

    /// <summary>The «Настройки» tab.</summary>
    public TepSettingsTabViewModel SettingsTab { get; }

    /// <summary>The window title: the localized plugin name.</summary>
    public string Title => TepPlugin.DisplayName;

    /// <summary>
    ///     Binds the window to the active document: reloads the calculation settings and clears the
    ///     results of a document the window is no longer looking at.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Initialize(UIApplication uiApplication)
    {
        var document = uiApplication.ActiveUIDocument?.Document;

        // Results belong to the document that produced them: another document starts with an empty
        // table and cleared filters, while reopening the window keeps the last run visible.
        if (_document.HasChanged(document))
        {
            PositionsTab.Reset();
            ResultsTab.Reset();
            SourcesTab.Reset();
        }

        // No unsaved edits live in the settings fields: every open re-reads the settings.
        AppSettings settings = LoadSettings();
        SettingsTab.Initialize(settings);

        // Строки «Позиций» строятся по сохранённым настройкам: выбранные у позиций методы
        // восстанавливаются при каждом открытии окна.
        CatalogTab.Initialize(settings);

        // Вкладка «Результаты» показывает состояние модели на момент открытия окна: проверочные
        // элементы могли построить/удалить, пока окно было скрыто.
        _ = ResultsTab.RefreshAsync();
    }

    /// <summary>
    ///     Метод расчёта позиции изменён: отчёт пересчитывается по снимку последнего прогона (если он
    ///     есть). Ошибки пересчёта попадают в строку состояния «Расчёта», поэтому здесь они не
    ///     обрабатываются и UI не блокируется.
    /// </summary>
    private void OnMethodSelectionChanged(string positionId, string? methodId) =>
        _ = PositionsTab.ApplySelectedMethodAsync();

    private void OnRunCompleted(TepCalculationResult result)
    {
        SourcesTab.ShowResult(result);
        SettingsTab.ShowResult(result.Report);
        _document.Remember(PositionsTab.SourceDocumentKey);

        // Расчёт строит проверочные стены периметра и объёмы этажей: вкладка «Результаты» должна
        // показать их количество сразу, без отдельного «Обновить».
        _ = ResultsTab.RefreshAsync();
    }

    private AppSettings LoadSettings()
    {
        try
        {
            return _store.Load();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Tep: не удалось загрузить настройки.");
            return new AppSettings();
        }
    }
}
