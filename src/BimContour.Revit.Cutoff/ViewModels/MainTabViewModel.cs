using System;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Cutoff.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Cutoff.ViewModels;

/// <summary>
///     Вкладка «Главное»: все пять шагов пайплайна — высоты помещений, 3D-объёмы, выбор этажей,
///     внутренняя и внешняя отсечки.
/// </summary>
/// <remarks>
///     Команды шагов 1–3 — в <c>MainTabViewModel.Commands.cs</c>, шагов 4–5 —
///     в <c>MainTabViewModel.Cutoffs.cs</c>. Все шаги читают один общий выбор этажей
///     (<see cref="LevelSelectionViewModel" />); работа идёт на Revit-потоке через
///     <see cref="RevitTaskExecutor" />, прогресс — <see cref="ProgressWindowService" />, строки отчёта
///     уходят в общую вкладку <see cref="ResultsTabViewModel" />.
/// </remarks>
public sealed partial class MainTabViewModel : StatusViewModelBase
{
    private readonly RoomHeightService _roomHeights;
    private readonly RoomVolumeService _roomVolumes;
    private readonly InternalCutoffService _internalCutoffs;
    private readonly ExternalCutoffService _externalCutoffs;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly ResultsTabViewModel _results;
    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly ILogger<MainTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private Document? _document;
    private string? _documentKey;

    /// <summary>Создаёт вкладку «Главное».</summary>
    public MainTabViewModel(
        RoomHeightService roomHeights,
        RoomVolumeService roomVolumes,
        InternalCutoffService internalCutoffs,
        ExternalCutoffService externalCutoffs,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        ResultsTabViewModel results,
        LevelSelectionViewModel levelSelection,
        JsonSettingsStore<AppSettings> settings,
        ILogger<MainTabViewModel> logger)
    {
        _roomHeights = roomHeights;
        _roomVolumes = roomVolumes;
        _internalCutoffs = internalCutoffs;
        _externalCutoffs = externalCutoffs;
        _revit = revit;
        _progress = progress;
        _results = results;
        _settings = settings;
        _logger = logger;
        LevelSelection = levelSelection;
    }

    /// <summary>Срабатывает после успешной операции: окно переключается на «Результаты».</summary>
    public event Action? RunCompleted;

    /// <summary>Единственная таблица этажей; её читают все шаги пайплайна.</summary>
    public LevelSelectionViewModel LevelSelection { get; }

    /// <summary>Идёт ли длительная операция.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Текущие параметры внутренней отсечки из настроек — для подписи в карточке шага 4.</summary>
    [ObservableProperty]
    private string _internalSettingsText = string.Empty;

    /// <summary>Текущие параметры внешней отсечки из настроек — для подписи в карточке шага 5.</summary>
    [ObservableProperty]
    private string _externalSettingsText = string.Empty;

    /// <summary>Привязывает вкладку к документу, перечитывает уровни и текущие параметры шагов.</summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;
        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null) return;

        _document = document;
        _documentKey = DocumentIdentity.Key(document);

        LevelSelection.Reload(document);
        ApplySettings();

        _results.Attach(uiApplication);
        SetStatus("Отметьте этажи (шаг 3; ничего не отмечено — все этажи) и выполните шаг.", StatusMessageType.Info);
    }

    private AppSettings LoadSettings()
    {
        try
        {
            return _settings.Load();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Cutoff: не удалось загрузить настройки.");
            return new AppSettings();
        }
    }
}
