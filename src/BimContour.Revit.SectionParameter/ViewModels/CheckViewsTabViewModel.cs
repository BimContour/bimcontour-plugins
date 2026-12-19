using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.SectionParameter.Core.Planning;
using BimContour.Revit.SectionParameter.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SectionParameter.ViewModels;

/// <summary>
///     Represents the «Виды проверки» tab: one row per included form, its planned 3D view and the
///     existence status, with commands that create and open the views. The table is rebuilt from the
///     «Настройка» tab every time the tab is entered; the selection survives the rebuild.
/// </summary>
public sealed partial class CheckViewsTabViewModel : StatusViewModelBase
{
    private const string EmptyPlanMessage = "Отметьте формы на вкладке «Настройка», чтобы увидеть виды для проверки.";
    private const string NoDocumentMessage = "Откройте документ, чтобы увидеть виды для проверки.";

    private readonly RevitTaskExecutor _revit;
    private readonly CheckViewService _service;
    private readonly SetupTabViewModel _setupTab;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<CheckViewsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private bool _hasExistingSelection;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _emptyMessage = EmptyPlanMessage;
    [ObservableProperty] private bool _isBusy;

    public ObservableCollection<CheckViewRowViewModel> Rows { get; } = new();

    public CheckViewsTabViewModel(
        RevitTaskExecutor revit,
        CheckViewService service,
        SetupTabViewModel setupTab,
        ProgressWindowService progress,
        ILogger<CheckViewsTabViewModel> logger)
    {
        _revit = revit;
        _service = service;
        _setupTab = setupTab;
        _progress = progress;
        _logger = logger;
    }

    partial void OnIsBusyChanged(bool value)
    {
        CreateViewsCommand.NotifyCanExecuteChanged();
        OpenViewsCommand.NotifyCanExecuteChanged();
        OpenRowCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    ///     Keeps the UI application the commands run against; called on every window open.
    /// </summary>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    /// <summary>
    ///     Rebuilds the table from the current «Настройка» state and refreshes the existence status
    ///     against the document. Called when the tab is selected; the row selection survives.
    /// </summary>
    public void RefreshFromSetupTab()
    {
        var plan = CheckViewPlanBuilder.Build(_setupTab.ToPlanRows());
        _revit.Post(() =>
        {
            try
            {
                var document = _uiApplication?.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        EmptyMessage = NoDocumentMessage;
                        ReplaceRows(Array.Empty<CheckViewPlanRow>(), new HashSet<string>(StringComparer.Ordinal));
                        SetStatus(NoDocumentMessage, StatusMessageType.Error);
                    });
                    return;
                }

                var existingNames = _service.ListExistingViewNames(document);
                _dispatcher.InvokeIfNeeded(() =>
                {
                    EmptyMessage = EmptyPlanMessage;
                    ReplaceRows(plan, existingNames);
                    SetStatus(string.Empty, StatusMessageType.Info);
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to refresh the check views.");
                _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось обновить виды для проверки: {exception.Message}", StatusMessageType.Error));
            }
        });
    }

    /// <summary>
    ///     Selects or clears the selection flag on every row.
    /// </summary>
    public void SelectAll(bool select)
    {
        foreach (var row in Rows)
            row.IsSelected = select;
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void CreateViews()
    {
        var parameterName = _setupTab.TargetParameterName.Trim();
        if (parameterName.Length == 0)
        {
            SetStatus("Укажите параметр секции на вкладке «Настройка».", StatusMessageType.Error);
            return;
        }

        var plan = Rows.Where(row => row.IsSelected).Select(row => row.Plan).ToList();
        if (plan.Count == 0)
        {
            SetStatus("Отметьте хотя бы один вид.", StatusMessageType.Error);
            return;
        }

        _logger.LogInformation("SectionParameter: запрошено создание проверочных видов — отмечено: {Count}.", plan.Count);
        IsBusy = true;
        _progress.Show("Создание проверочных видов", _uiApplication?.MainWindowHandle ?? IntPtr.Zero);
        _revit.Post(() =>
        {
            try
            {
                CreateViewsInRevit(parameterName, plan);
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    /// <summary>
    ///     Blocks both view commands while one of them is still queued or executing.
    /// </summary>
    private bool CanRun() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void OpenViews()
    {
        var plan = Rows.Where(row => row.IsSelected && row.HasView).Select(row => row.Plan).ToList();
        if (plan.Count == 0)
        {
            SetStatus("Отметьте хотя бы один существующий вид.", StatusMessageType.Error);
            return;
        }

        _logger.LogInformation("SectionParameter: запрошено открытие проверочных видов — отмечено: {Count}.", plan.Count);
        IsBusy = true;
        _progress.Show("Открытие проверочных видов", _uiApplication?.MainWindowHandle ?? IntPtr.Zero);
        _revit.Post(() =>
        {
            try
            {
                OpenViewsInRevit(plan);
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    /// <summary>
    ///     Opens one row's view directly from the table. The row's «Есть» flag says the view existed
    ///     at the last refresh; the click asks the document again, so a view deleted since then is
    ///     reported instead of opened.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenRow))]
    private void OpenRow(CheckViewRowViewModel? row)
    {
        if (row is null || _uiApplication is null) return;

        var uiApplication = _uiApplication;
        var plan = row.Plan;
        _logger.LogInformation("SectionParameter: запрошено открытие проверочного вида «{Name}».", plan.ViewName);
        _revit.Post(() => OpenRowInRevit(uiApplication, plan));
    }

    private bool CanOpenRow(CheckViewRowViewModel? row) => !IsBusy && row is { HasView: true };

    private void OpenRowInRevit(UIApplication uiApplication, CheckViewPlanRow plan)
    {
        try
        {
            var uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument is null)
            {
                _dispatcher.InvokeIfNeeded(() => SetStatus("Откройте документ, чтобы открыть вид.", StatusMessageType.Error));
                return;
            }

            var outcomes = _service.OpenViews(uiDocument, new[] { plan });
            _dispatcher.InvokeIfNeeded(() =>
            {
                ApplyOpenOutcomes(outcomes);
                var outcome = outcomes[0];
                switch (outcome.Status)
                {
                    case CheckViewOutcomeStatus.Opened:
                        SetStatus($"Открыт вид «{plan.ViewName}».", StatusMessageType.Info);
                        break;
                    case CheckViewOutcomeStatus.Missing:
                        SetStatus($"Вид «{plan.ViewName}» не найден в документе.", StatusMessageType.Error);
                        break;
                    default:
                        SetStatus($"Не удалось открыть вид: {outcome.Message}", StatusMessageType.Error);
                        break;
                }
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to open the check view.");
            _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось открыть вид: {exception.Message}", StatusMessageType.Error));
        }
    }

    private void CreateViewsInRevit(string parameterName, List<CheckViewPlanRow> plan)
    {
        var started = Stopwatch.StartNew();
        try
        {
            var document = _uiApplication?.ActiveUIDocument?.Document;
            if (document is null)
            {
                _dispatcher.InvokeIfNeeded(() => SetStatus("Откройте документ, чтобы создать виды.", StatusMessageType.Error));
                return;
            }

            var outcomes = _service.CreateViews(document, parameterName, plan, _progress.Report);
            _logger.LogInformation(
                "SectionParameter: команда создания проверочных видов завершена за {Elapsed} мс — создано: {Created} из {Count}.",
                started.ElapsedMilliseconds,
                outcomes.Count(outcome => outcome.Status is CheckViewOutcomeStatus.Created or CheckViewOutcomeStatus.CreatedWithoutFilter),
                outcomes.Count);
            _dispatcher.InvokeIfNeeded(() =>
            {
                ApplyCreateOutcomes(outcomes);
                SetStatus(
                    CheckViewSummary.FormatCreate(outcomes),
                    CheckViewSummary.HasProblems(outcomes) ? StatusMessageType.Error : StatusMessageType.Info);
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to create check views.");
            _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось создать виды: {exception.Message}", StatusMessageType.Error));
        }
    }

    private void OpenViewsInRevit(List<CheckViewPlanRow> plan)
    {
        var started = Stopwatch.StartNew();
        try
        {
            var uiDocument = _uiApplication?.ActiveUIDocument;
            if (uiDocument is null)
            {
                _dispatcher.InvokeIfNeeded(() => SetStatus("Откройте документ, чтобы открыть виды.", StatusMessageType.Error));
                return;
            }

            var outcomes = _service.OpenViews(uiDocument, plan, _progress.Report);
            _logger.LogInformation(
                "SectionParameter: команда открытия проверочных видов завершена за {Elapsed} мс — открыто: {Opened} из {Count}.",
                started.ElapsedMilliseconds,
                outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Opened),
                outcomes.Count);
            _dispatcher.InvokeIfNeeded(() =>
            {
                ApplyOpenOutcomes(outcomes);
                SetStatus(
                    CheckViewSummary.FormatOpen(outcomes),
                    outcomes.All(outcome => outcome.Status == CheckViewOutcomeStatus.Opened)
                        ? StatusMessageType.Info
                        : StatusMessageType.Error);
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to open check views.");
            _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось открыть виды: {exception.Message}", StatusMessageType.Error));
        }
    }

    /// <summary>
    ///     Replaces the table's rows; rows whose form was selected before the rebuild stay selected.
    /// </summary>
    private void ReplaceRows(IReadOnlyList<CheckViewPlanRow> plan, HashSet<string> existingNames)
    {
        var selectedKeys = new HashSet<string>(
            Rows.Where(row => row.IsSelected).Select(row => row.Plan.Key),
            StringComparer.Ordinal);

        Rows.Clear();
        foreach (var planned in plan)
        {
            var row = new CheckViewRowViewModel(planned, selectedKeys.Contains(planned.Key), existingNames.Contains(planned.ViewName));
            row.PropertyChanged += OnRowPropertyChanged;
            Rows.Add(row);
        }

        UpdateSelectionState();
        UpdateEmptyState();
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CheckViewRowViewModel.IsSelected)) UpdateSelectionState();
    }

    private void UpdateSelectionState()
    {
        HasSelection = Rows.Any(row => row.IsSelected);
        HasExistingSelection = Rows.Any(row => row.IsSelected && row.HasView);
        OpenRowCommand.NotifyCanExecuteChanged();
    }

    private void UpdateEmptyState() => IsEmpty = Rows.Count == 0;

    /// <summary>
    ///     Marks the rows whose views now exist, so the table and the «Открыть вид» availability
    ///     follow the creation immediately.
    /// </summary>
    private void ApplyCreateOutcomes(IReadOnlyList<CheckViewOutcome> outcomes)
    {
        var outcomesByKey = outcomes.ToDictionary(outcome => outcome.Key);
        foreach (var row in Rows)
        {
            if (!outcomesByKey.TryGetValue(row.Plan.Key, out var outcome)) continue;

            if (outcome.Status is CheckViewOutcomeStatus.Created or CheckViewOutcomeStatus.CreatedWithoutFilter or CheckViewOutcomeStatus.AlreadyExists)
                row.HasView = true;
        }

        UpdateSelectionState();
    }

    /// <summary>
    ///     Marks the rows whose views turned out missing while opening, so the table no longer
    ///     offers them until the next refresh.
    /// </summary>
    private void ApplyOpenOutcomes(IReadOnlyList<CheckViewOutcome> outcomes)
    {
        var outcomesByKey = outcomes.ToDictionary(outcome => outcome.Key);
        foreach (var row in Rows)
        {
            if (outcomesByKey.TryGetValue(row.Plan.Key, out var outcome) && outcome.Status == CheckViewOutcomeStatus.Missing)
                row.HasView = false;
        }

        UpdateSelectionState();
    }
}
