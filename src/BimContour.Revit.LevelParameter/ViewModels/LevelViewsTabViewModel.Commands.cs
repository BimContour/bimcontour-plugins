using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.UI;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Models;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     The commands of the «Планы»/«3D» tabs: creating the views on the Revit thread and opening
///     them, plus the row bookkeeping the tables follow.
/// </summary>
public abstract partial class LevelViewsTabViewModel
{
    [RelayCommand(CanExecute = nameof(CanCreate))]
    private void CreateViews()
    {
        var plan = Rows.Where(row => row.IsSelected).Select(row => row.Plan).ToList();
        if (plan.Count == 0)
        {
            SetStatus(NoSelectionMessage, StatusMessageType.Error);
            return;
        }

        var template = SelectedTemplate;
        var parameterName = _setupTab.TargetParameterName.Trim();
        var applyFilter = ApplyFilter;
        _logger.LogInformation("LevelParameter: запрошено создание видов уровня — отмечено: {Count}.", plan.Count);
        IsBusy = true;
        _progress.Show(CreateProgressTitle, _uiApplication?.MainWindowHandle ?? IntPtr.Zero);
        _revit.Post(() =>
        {
            try
            {
                CreateViewsInRevit(template, parameterName, applyFilter, plan);
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    /// <summary>
    ///     Blocks a second run while the other view command is still queued or executing.
    /// </summary>
    private bool CanRun() => !IsBusy;

    /// <summary>
    ///     Opens one row's view directly from the table. The row's «Есть» flag says the view existed
    ///     at the last refresh; the click asks the document again, so a view deleted since then is
    ///     reported instead of opened.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenRow))]
    private void OpenRow(LevelViewRowViewModel? row)
    {
        if (row is null || _uiApplication is null) return;

        var uiApplication = _uiApplication;
        var plan = row.Plan;
        _logger.LogInformation("LevelParameter: запрошено открытие вида уровня «{Name}».", plan.ViewName);
        _revit.Post(() => OpenRowInRevit(uiApplication, plan));
    }

    private bool CanOpenRow(LevelViewRowViewModel? row) => !IsBusy && row is { HasView: true };

    private void OpenRowInRevit(UIApplication uiApplication, LevelViewPlanRow plan)
    {
        try
        {
            var uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument is null)
            {
                _dispatcher.InvokeIfNeeded(() => SetStatus("Откройте документ, чтобы открыть вид.", StatusMessageType.Error));
                return;
            }

            var outcomes = _service.OpenViews(uiDocument, Kind, new[] { plan });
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
            _logger.LogError(exception, "Failed to open the level view.");
            _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось открыть вид: {exception.Message}", StatusMessageType.Error));
        }
    }

    /// <summary>
    ///     A template is required on the tabs that demand it; the 3D tab creates the view without one,
    ///     with the isolation filter only.
    /// </summary>
    private bool CanCreate() => !IsBusy && (SelectedTemplate is not null || !TemplateRequired);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void OpenViews()
    {
        var plan = Rows.Where(row => row.IsSelected && row.HasView).Select(row => row.Plan).ToList();
        if (plan.Count == 0)
        {
            SetStatus("Отметьте хотя бы один существующий вид.", StatusMessageType.Error);
            return;
        }

        _logger.LogInformation("LevelParameter: запрошено открытие видов уровня — отмечено: {Count}.", plan.Count);
        IsBusy = true;
        _progress.Show(OpenProgressTitle, _uiApplication?.MainWindowHandle ?? IntPtr.Zero);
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

    private void CreateViewsInRevit(ViewTemplateOption? template, string parameterName, bool applyFilter, List<LevelViewPlanRow> plan)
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

            var outcomes = _service.CreateViews(
                document, template, Kind, parameterName, plan, _progress.Report, applyFilter);
            _logger.LogInformation(
                "LevelParameter: команда создания видов уровня завершена за {Elapsed} мс — создано: {Created} из {Count}.",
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
            _logger.LogError(exception, "Failed to create the level views.");
            _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось создать виды: {exception.Message}", StatusMessageType.Error));
        }
    }

    private void OpenViewsInRevit(List<LevelViewPlanRow> plan)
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

            var outcomes = _service.OpenViews(uiDocument, Kind, plan, _progress.Report);
            _logger.LogInformation(
                "LevelParameter: команда открытия видов уровня завершена за {Elapsed} мс — открыто: {Opened} из {Count}.",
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
            _logger.LogError(exception, "Failed to open the level views.");
            _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось открыть виды: {exception.Message}", StatusMessageType.Error));
        }
    }

    /// <summary>
    ///     Replaces the table's rows; rows whose level was selected before the rebuild stay selected.
    /// </summary>
    private void ReplaceRows(IReadOnlyList<LevelViewPlanRow> plan, HashSet<string> existingNames)
    {
        var selectedKeys = new HashSet<string>(
            Rows.Where(row => row.IsSelected).Select(row => row.Plan.Key),
            StringComparer.Ordinal);

        Rows.Clear();
        foreach (var planned in plan)
        {
            var row = new LevelViewRowViewModel(planned, selectedKeys.Contains(planned.Key), existingNames.Contains(planned.ViewName));
            row.PropertyChanged += OnRowPropertyChanged;
            Rows.Add(row);
        }

        UpdateSelectionState();
        UpdateEmptyState();
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LevelViewRowViewModel.IsSelected)) UpdateSelectionState();
    }

    private void UpdateSelectionState()
    {
        HasSelection = Rows.Any(row => row.IsSelected);
        HasExistingSelection = Rows.Any(row => row.IsSelected && row.HasView);
        OpenRowCommand.NotifyCanExecuteChanged();
    }

    private void UpdateEmptyState() => IsEmpty = Rows.Count == 0;

    /// <summary>
    ///     Marks the rows whose views now exist, so the table and the «Открыть» availability follow
    ///     the creation immediately.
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
    ///     Marks the rows whose views turned out missing while opening, so the table no longer offers
    ///     them until the next refresh.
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
