using System;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.SmartContour.Core.Dimensions;
using BimContour.Revit.SmartContour.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SmartContour.ViewModels;

/// <summary>
///     The «Размеры» tab: the chain options, the run command and the table of planned and created
///     dimension chains. The run executes on the Revit thread through the shared external-event
///     executor and reports progress in the shared progress window.
/// </summary>
public sealed partial class DimensionsTabViewModel : StatusViewModelBase
{
    private readonly DimensionChainService _service;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<DimensionsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private TableFilterController? _tableFilter;

    [ObservableProperty] private double _chainOffsetMillimeters = 1000.0;
    [ObservableProperty] private bool _oneChainPerFacade = true;
    [ObservableProperty] private double _chainMaxLengthMillimeters = 10_000.0;
    [ObservableProperty] private double _jogMaxLengthMillimeters = 1500.0;
    [ObservableProperty] private bool _useAxisAnchors = true;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _summaryText = string.Empty;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _emptyMessage = "Постройте размерные цепочки, чтобы увидеть результат.";

    public DimensionsTabViewModel(
        DimensionChainService service,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        JsonSettingsStore<AppSettings> store,
        ILogger<DimensionsTabViewModel> logger)
    {
        _service = service;
        _revit = revit;
        _progress = progress;
        _store = store;
        _logger = logger;
        Rows = CollectionViewSource.GetDefaultView(AllRows);
    }

    /// <summary>Every row of the last run, before filtering.</summary>
    public BulkObservableCollection<DimensionChainRow> AllRows { get; } = new();

    /// <summary>The filtered view bound to the table.</summary>
    public ICollectionView Rows { get; }

    partial void OnIsBusyChanged(bool value) => BuildChainsCommand.NotifyCanExecuteChanged();

    /// <summary>Binds the tab to the window's UI application and fills the fields from the settings.</summary>
    public void Initialize(UIApplication uiApplication, AppSettings settings)
    {
        _uiApplication = uiApplication;
        ChainOffsetMillimeters = settings.DimensionChainOffsetMillimeters;
        OneChainPerFacade = settings.DimensionOneChainPerFacade;
        ChainMaxLengthMillimeters = settings.DimensionChainMaxLengthMillimeters;
        JogMaxLengthMillimeters = settings.DimensionJogMaxLengthMillimeters;
        UseAxisAnchors = settings.DimensionUseAxisAnchors;
    }

    /// <summary>Stores the live tab state into the settings object.</summary>
    public void ApplyTo(AppSettings settings)
    {
        settings.DimensionChainOffsetMillimeters = Math.Max(0.0, ChainOffsetMillimeters);
        settings.DimensionOneChainPerFacade = OneChainPerFacade;
        settings.DimensionChainMaxLengthMillimeters = Math.Max(0.0, ChainMaxLengthMillimeters);
        settings.DimensionJogMaxLengthMillimeters = Math.Max(0.0, JogMaxLengthMillimeters);
        settings.DimensionUseAxisAnchors = UseAxisAnchors;
    }

    /// <summary>Wires the table's header filters to the empty state.</summary>
    public void AttachTableFilter(TableFilterController controller)
    {
        if (_tableFilter is not null) return;

        _tableFilter = controller;
        controller.Changed += (_, _) => _dispatcher.InvokeIfNeeded(UpdateEmptyState);
    }

    /// <summary>Builds the chains and creates the dimensions on the active plan.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void BuildChains() => Run();

    private bool CanRun() => !IsBusy;

    private void Run()
    {
        var uiApplication = _uiApplication;
        if (uiApplication?.ActiveUIDocument is null)
        {
            SetStatus("Откройте документ, чтобы построить размерные цепочки.", StatusMessageType.Error);
            return;
        }

        SaveSettings();
        IsBusy = true;
        SetStatus("Чтение перекрытий и поиск привязок…", StatusMessageType.Info);
        _progress.Show("Размерные цепочки перекрытий", uiApplication.MainWindowHandle);

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus("Документ закрыт — запуск отменён.", StatusMessageType.Error));
                    return;
                }

                var result = _service.Build(uiApplication, CreateOptions(), _progress.Report);
                _dispatcher.InvokeIfNeeded(() =>
                {
                    AllRows.ReplaceAll(result.Rows);
                    SummaryText = result.Summary;
                    SetStatus(result.Summary, result.HasProblems ? StatusMessageType.Error : StatusMessageType.Info);
                    UpdateEmptyState();
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "SmartContour: не удалось построить размерные цепочки.");
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus("Не удалось построить размерные цепочки: " + exception.Message, StatusMessageType.Error));
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private DimensionChainOptions CreateOptions() => new()
    {
        ChainOffsetMillimeters = ChainOffsetMillimeters,
        OneChainPerFacade = OneChainPerFacade,
        ChainMaxLengthMillimeters = ChainMaxLengthMillimeters,
        JogMaxLengthMillimeters = JogMaxLengthMillimeters,
        UseAxisAnchors = UseAxisAnchors
    };

    private void UpdateEmptyState()
    {
        IsEmpty = Rows.IsEmpty;
        EmptyMessage = AllRows.Count == 0
            ? "Постройте размерные цепочки, чтобы увидеть результат."
            : "Ничего не найдено по заданным фильтрам.";
    }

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
            _logger.LogWarning(exception, "SmartContour: не удалось сохранить настройки размерных цепочек.");
        }
    }
}
