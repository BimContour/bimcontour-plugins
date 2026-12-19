using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.SmartMarks.Core;
using BimContour.Revit.SmartMarks.Core.Placement;
using BimContour.Revit.SmartMarks.Models;
using BimContour.Revit.SmartMarks.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SmartMarks.ViewModels;

/// <summary>
///     The «Расстановка» tab: the placement policy, the tag type and the two run commands. Both runs
///     execute on the Revit thread through the shared external-event executor and report progress in the
///     shared progress window; the result feeds the «Результаты» table.
/// </summary>
public sealed partial class PlaceTabViewModel : StatusViewModelBase
{
    private const int AutoModeIndex = 0;
    private const int InsideOnlyModeIndex = 1;
    private const int OutsideOnlyModeIndex = 2;

    private readonly SmartMarksEngine _engine;
    private readonly RoomTagCatalog _catalog;
    private readonly ResultsTabViewModel _resultsTab;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<PlaceTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    [ObservableProperty] private RoomTagTypeOption? _selectedTagType;
    [ObservableProperty] private int _modeIndex;
    [ObservableProperty] private double _desiredClearanceMillimeters = SmartMarksDefaults.DesiredClearanceMillimeters;
    [ObservableProperty] private double _obstacleMarginMillimeters = SmartMarksDefaults.ObstacleMarginMillimeters;
    [ObservableProperty] private double _tagMarginMillimeters = SmartMarksDefaults.TagMarginMillimeters;
    [ObservableProperty] private double _outsideOffsetMillimeters = SmartMarksDefaults.OutsideOffsetMillimeters;
    [ObservableProperty] private bool _allowOutside = true;
    [ObservableProperty] private bool _allowNeighbor = true;
    [ObservableProperty] private bool _moveExistingTags = true;
    [ObservableProperty] private bool _createMissingTags = true;
    [ObservableProperty] private bool _isBusy;

    /// <summary>Raised on the UI thread after a run filled the results table.</summary>
    public event Action? RunCompleted;

    /// <summary>Creates the tab view model.</summary>
    public PlaceTabViewModel(
        SmartMarksEngine engine,
        RoomTagCatalog catalog,
        ResultsTabViewModel resultsTab,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        JsonSettingsStore<AppSettings> store,
        ILogger<PlaceTabViewModel> logger)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _resultsTab = resultsTab ?? throw new ArgumentNullException(nameof(resultsTab));
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));
        _progress = progress ?? throw new ArgumentNullException(nameof(progress));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>The room tag types of the active document.</summary>
    public ObservableCollection<RoomTagTypeOption> TagTypes { get; } = new();

    partial void OnIsBusyChanged(bool value)
    {
        PlaceCommand.NotifyCanExecuteChanged();
        CheckCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Binds the tab to the window's UI application and fills the fields from the settings.</summary>
    public void Initialize(UIApplication uiApplication, AppSettings settings)
    {
        _uiApplication = uiApplication;
        ModeIndex = ToModeIndex(settings.Mode);
        DesiredClearanceMillimeters = settings.DesiredClearanceMillimeters;
        ObstacleMarginMillimeters = settings.ObstacleMarginMillimeters;
        TagMarginMillimeters = settings.TagMarginMillimeters;
        OutsideOffsetMillimeters = settings.OutsideOffsetMillimeters;
        AllowOutside = settings.AllowOutside;
        AllowNeighbor = settings.AllowNeighborRoom;
        MoveExistingTags = settings.MoveExistingTags;
        CreateMissingTags = settings.CreateMissingTags;
        LoadTagTypes(uiApplication, settings.SelectedTagTypeName);
    }

    /// <summary>Stores the live tab state into the settings object.</summary>
    public void ApplyTo(AppSettings settings)
    {
        settings.Mode = ToMode(ModeIndex);
        settings.DesiredClearanceMillimeters = Math.Max(0.0, DesiredClearanceMillimeters);
        settings.ObstacleMarginMillimeters = Math.Max(0.0, ObstacleMarginMillimeters);
        settings.TagMarginMillimeters = Math.Max(0.0, TagMarginMillimeters);
        settings.OutsideOffsetMillimeters = Math.Max(0.0, OutsideOffsetMillimeters);
        settings.AllowOutside = AllowOutside;
        settings.AllowNeighborRoom = AllowNeighbor;
        settings.MoveExistingTags = MoveExistingTags;
        settings.CreateMissingTags = CreateMissingTags;
        settings.SelectedTagTypeName = SelectedTagType?.DisplayName ?? string.Empty;
    }

    /// <summary>Plans the placement and writes it to the model.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Place() => Run(apply: true);

    /// <summary>Plans the placement and fills the table without changing the model.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Check() => Run(apply: false);

    private bool CanRun() => !IsBusy;

    private void Run(bool apply)
    {
        var uiApplication = _uiApplication;
        if (uiApplication?.ActiveUIDocument is null)
        {
            SetStatus("Откройте документ, чтобы расставить марки.", StatusMessageType.Error);
            return;
        }

        if (TagTypes.Count == 0)
        {
            SetStatus("В документе нет типов марок помещений.", StatusMessageType.Error);
            return;
        }

        SaveSettings();

        var title = apply ? "Умная расстановка марок" : "Проверка расстановки марок";
        var startMessage = apply ? "Сбор помещений и элементов…" : "Проверка без изменений…";

        IsBusy = true;
        SetStatus(startMessage, StatusMessageType.Info);
        _progress.Show(title, uiApplication.MainWindowHandle);

        _revit.Post(() =>
        {
            try
            {
                // Re-read the document on the Revit thread: the active document may have changed while
                // the action was queued.
                if (uiApplication.ActiveUIDocument?.Document is null)
                {
                    _dispatcher.InvokeIfNeeded(() =>
                        SetStatus("Документ закрыт — запуск отменён.", StatusMessageType.Error));
                    return;
                }

                var result = _engine.Run(uiApplication, CreateRequest(apply), _progress.Report);
                _dispatcher.InvokeIfNeeded(() =>
                {
                    _resultsTab.Show(result);
                    if (result.Layout.Rows.Count == 0)
                    {
                        SetStatus("На плане нет видимых помещений для обработки.", StatusMessageType.Error);
                    }
                    else
                    {
                        SetStatus(result.Layout.Summary, result.Layout.HasProblems
                            ? StatusMessageType.Error
                            : StatusMessageType.Info);
                        RunCompleted?.Invoke();
                    }
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "SmartMarks: не удалось расставить марки.");
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus("Не удалось расставить марки: " + exception.Message, StatusMessageType.Error));
            }
            finally
            {
                // Strictly after the work and the UI update: a modal dialog must not appear over a
                // progress window stuck at 100 %, and a run must never leave the window open.
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private SmartMarksRequest CreateRequest(bool apply) => new()
    {
        Options = new TagPlacementOptions
        {
            Mode = ToMode(ModeIndex),
            DesiredClearanceMillimeters = DesiredClearanceMillimeters,
            ObstacleMarginMillimeters = ObstacleMarginMillimeters,
            TagMarginMillimeters = TagMarginMillimeters,
            OutsideOffsetMillimeters = OutsideOffsetMillimeters,
            AllowOutside = AllowOutside,
            AllowNeighborRoom = AllowNeighbor,
            AvoidExistingTags = true,
            AllowBestEffort = true
        },
        TagTypeId = SelectedTagType?.TypeId,
        MoveExistingTags = MoveExistingTags,
        CreateMissingTags = CreateMissingTags,
        Apply = apply
    };

    private void LoadTagTypes(UIApplication uiApplication, string? preferredName)
    {
        TagTypes.Clear();
        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null) return;

        try
        {
            foreach (var option in _catalog.Load(document)) TagTypes.Add(option);
            SelectedTagType = _catalog.ResolveDefault(TagTypes, preferredName);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "SmartMarks: не удалось прочитать типы марок помещений.");
            SetStatus("Не удалось прочитать типы марок помещений.", StatusMessageType.Error);
        }
    }

    private static int ToModeIndex(TagPlacementMode mode) => mode switch
    {
        TagPlacementMode.InsideOnly => InsideOnlyModeIndex,
        TagPlacementMode.OutsideOnly => OutsideOnlyModeIndex,
        _ => AutoModeIndex
    };

    private static TagPlacementMode ToMode(int index) => index switch
    {
        InsideOnlyModeIndex => TagPlacementMode.InsideOnly,
        OutsideOnlyModeIndex => TagPlacementMode.OutsideOnly,
        _ => TagPlacementMode.Auto
    };

    /// <summary>
    ///     Persists the live field values before a run. Best effort: an unwritable settings file must not
    ///     block the run the user asked for. Loaded first, so the saved window geometry and column widths
    ///     survive.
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
            _logger.LogWarning(exception, "SmartMarks: не удалось сохранить настройки.");
        }
    }
}
