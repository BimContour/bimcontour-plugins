using System;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.SmartContour.Core;
using BimContour.Revit.SmartContour.Core.Results;
using BimContour.Revit.SmartContour.Core.Settings;
using BimContour.Revit.SmartContour.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SmartContour.ViewModels;

/// <summary>
///     The «Построение» tab: the crop and union settings and the two run commands. Both runs execute
///     on the Revit thread through the shared external-event executor and report progress in the
///     shared progress window; the result feeds the «Результаты» table.
/// </summary>
public sealed partial class BuildTabViewModel : StatusViewModelBase
{
    private readonly ContourEngine _engine;
    private readonly ResultsTabViewModel _resultsTab;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<BuildTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    [ObservableProperty] private double _cropPaddingMillimeters = SmartContourDefaults.CropPaddingMillimeters;
    [ObservableProperty] private double _cropMergeToleranceMillimeters = SmartContourDefaults.CropMergeToleranceMillimeters;
    [ObservableProperty] private double _cropMinEdgeMillimeters = SmartContourDefaults.CropMinEdgeMillimeters;
    [ObservableProperty] private bool _cropIncludeRooms = true;
    [ObservableProperty] private bool _cropSelectedOnly;

    [ObservableProperty] private bool _unionIncludeHoles = true;
    [ObservableProperty] private bool _unionShowInnerEdges;
    [ObservableProperty] private bool _unionCreateLines = true;
    [ObservableProperty] private bool _unionRemovePreviousLines = true;

    [ObservableProperty] private bool _isBusy;

    /// <summary>Raised on the UI thread after a run filled the results table.</summary>
    public event Action? RunCompleted;

    public BuildTabViewModel(
        ContourEngine engine,
        ResultsTabViewModel resultsTab,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        JsonSettingsStore<AppSettings> store,
        ILogger<BuildTabViewModel> logger)
    {
        _engine = engine;
        _resultsTab = resultsTab;
        _revit = revit;
        _progress = progress;
        _store = store;
        _logger = logger;
    }

    partial void OnIsBusyChanged(bool value)
    {
        BuildCropCommand.NotifyCanExecuteChanged();
        BuildUnionCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Binds the tab to the window's UI application and fills the fields from the settings.</summary>
    public void Initialize(UIApplication uiApplication, AppSettings settings)
    {
        _uiApplication = uiApplication;
        CropPaddingMillimeters = settings.CropPaddingMillimeters;
        CropMergeToleranceMillimeters = settings.CropMergeToleranceMillimeters;
        CropMinEdgeMillimeters = settings.CropMinEdgeMillimeters;
        CropIncludeRooms = settings.CropIncludeRooms;
        CropSelectedOnly = settings.CropSelectedOnly;

        UnionIncludeHoles = settings.UnionIncludeHoles;
        UnionShowInnerEdges = settings.UnionShowInnerEdges;
        UnionCreateLines = settings.UnionCreateLines;
        UnionRemovePreviousLines = settings.UnionRemovePreviousLines;
    }

    /// <summary>Stores the live tab state into the settings object.</summary>
    public void ApplyTo(AppSettings settings)
    {
        settings.CropPaddingMillimeters = Math.Max(0.0, CropPaddingMillimeters);
        settings.CropMergeToleranceMillimeters = Math.Max(0.0, CropMergeToleranceMillimeters);
        settings.CropMinEdgeMillimeters = Math.Max(0.0, CropMinEdgeMillimeters);
        settings.CropIncludeRooms = CropIncludeRooms;
        settings.CropSelectedOnly = CropSelectedOnly;

        settings.UnionIncludeHoles = UnionIncludeHoles;
        settings.UnionShowInnerEdges = UnionShowInnerEdges;
        settings.UnionCreateLines = UnionCreateLines;
        settings.UnionRemovePreviousLines = UnionRemovePreviousLines;
    }

    /// <summary>Builds and applies the crop contour of the active plan.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void BuildCrop() => Run(ContourMode.ViewCrop);

    /// <summary>Builds the union contour of the selected or active-level floors.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void BuildUnion() => Run(ContourMode.FloorUnion);

    private bool CanRun() => !IsBusy;

    private void Run(ContourMode mode)
    {
        var uiApplication = _uiApplication;
        if (uiApplication?.ActiveUIDocument is null)
        {
            SetStatus("Откройте документ, чтобы построить контур.", StatusMessageType.Error);
            return;
        }

        SaveSettings();

        var title = mode == ContourMode.ViewCrop ? "Обрезка вида по содержимому" : "Контур перекрытий";
        var startMessage = mode == ContourMode.ViewCrop
            ? "Сбор содержимого вида…"
            : "Чтение перекрытий…";

        IsBusy = true;
        SetStatus(startMessage, StatusMessageType.Info);
        _progress.Show(title, uiApplication.MainWindowHandle);

        _revit.Post(() =>
        {
            try
            {
                // The document is re-read on the Revit thread: the active document may have changed
                // while the action was queued.
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus("Документ закрыт — запуск отменён.", StatusMessageType.Error));
                    return;
                }

                var documentKey = DocumentIdentity.Key(document);
                var result = mode == ContourMode.ViewCrop
                    ? _engine.BuildCrop(uiApplication, CreateCropOptions(), _progress.Report)
                    : _engine.BuildUnion(uiApplication, CreateUnionOptions(), _progress.Report);

                _dispatcher.InvokeIfNeeded(() =>
                {
                    _resultsTab.Show(result, documentKey);
                    SetStatus(result.Summary, result.HasProblems ? StatusMessageType.Error : StatusMessageType.Info);
                    if (result.Rows.Count > 0) RunCompleted?.Invoke();
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "SmartContour: не удалось построить контур.");
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus("Не удалось построить контур: " + exception.Message, StatusMessageType.Error));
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

    private CropContourOptions CreateCropOptions() => new()
    {
        PaddingMillimeters = CropPaddingMillimeters,
        MergeToleranceMillimeters = CropMergeToleranceMillimeters,
        MinEdgeMillimeters = CropMinEdgeMillimeters,
        IncludeRooms = CropIncludeRooms,
        SelectedOnly = CropSelectedOnly
    };

    private UnionContourOptions CreateUnionOptions() => new()
    {
        IncludeHoles = UnionIncludeHoles,
        ShowInnerEdges = UnionShowInnerEdges,
        CreateLines = UnionCreateLines,
        RemovePreviousLines = UnionRemovePreviousLines
    };

    /// <summary>
    ///     Persists the live field values before a run. Best effort: an unwritable settings file must
    ///     not block the run the user asked for. Loaded first, so the saved window geometry and column
    ///     widths survive.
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
            _logger.LogWarning(exception, "SmartContour: не удалось сохранить настройки.");
        }
    }
}
