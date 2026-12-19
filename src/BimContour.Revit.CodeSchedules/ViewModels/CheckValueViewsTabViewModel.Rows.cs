using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.CodeSchedules.Core.CheckViews;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     The table half of <see cref="CheckValueViewsTabViewModel" />: the Revit-side create/open runs
///     and the row list maintenance.
/// </summary>
public sealed partial class CheckValueViewsTabViewModel
{
    private void CreateViewsInRevit(List<CheckViewSpec> plan, string codeParameterName)
    {
        try
        {
            var document = _uiApplication?.ActiveUIDocument?.Document;
            if (document is null)
            {
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus("Откройте документ, чтобы создать виды.", StatusMessageType.Error));
                return;
            }

            var outcomes = _service.CreateViews(document, plan, codeParameterName, _progress.Report);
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
            _logger.LogError(exception, "CodeSchedules: не удалось создать проверочные виды по значениям.");
            _dispatcher.InvokeIfNeeded(() =>
                SetStatus($"Не удалось создать виды: {exception.Message}", StatusMessageType.Error));
        }
    }

    private void OpenViewsInRevit(List<CheckViewSpec> plan)
    {
        try
        {
            var uiDocument = _uiApplication?.ActiveUIDocument;
            if (uiDocument is null)
            {
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus("Откройте документ, чтобы открыть виды.", StatusMessageType.Error));
                return;
            }

            var outcomes = _service.OpenViews(uiDocument, plan, _progress.Report);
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
            _logger.LogError(exception, "CodeSchedules: не удалось открыть проверочные виды по значениям.");
            _dispatcher.InvokeIfNeeded(() =>
                SetStatus($"Не удалось открыть виды: {exception.Message}", StatusMessageType.Error));
        }
    }

    /// <summary>
    ///     Opens one row's value check view; a missing view flips the row's «Есть» flag, exactly like
    ///     the batch run.
    /// </summary>
    private void OpenRowInRevit(UIApplication uiApplication, CheckViewSpec spec)
    {
        try
        {
            var uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument is null)
            {
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus("Откройте документ, чтобы открыть вид.", StatusMessageType.Error));
                return;
            }

            var outcomes = _service.OpenViews(uiDocument, new[] { spec });
            _dispatcher.InvokeIfNeeded(() =>
            {
                ApplyOpenOutcomes(outcomes);
                var outcome = outcomes[0];
                switch (outcome.Status)
                {
                    case CheckViewOutcomeStatus.Opened:
                        SetStatus($"Открыт вид «{spec.ViewName}».", StatusMessageType.Info);
                        break;
                    case CheckViewOutcomeStatus.Missing:
                        SetStatus($"Вид «{spec.ViewName}» не найден в документе.", StatusMessageType.Error);
                        break;
                    default:
                        SetStatus($"Не удалось открыть вид: {outcome.Message}", StatusMessageType.Error);
                        break;
                }
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "CodeSchedules: не удалось открыть вид «{Name}».", spec.ViewName);
            _dispatcher.InvokeIfNeeded(() =>
                SetStatus($"Не удалось открыть вид: {exception.Message}", StatusMessageType.Error));
        }
    }

    /// <summary>
    ///     Replaces the table's rows; rows whose spec key was selected before the rebuild stay
    ///     selected. The key covers the code, the parameter and the value, so a value that appeared
    ///     after the table was reloaded starts unselected.
    /// </summary>
    private void ReplaceRows(IReadOnlyList<CheckViewSpec> plan, HashSet<string> existingNames)
    {
        var selectedKeys = new HashSet<string>(
            Rows.Where(row => row.IsSelected).Select(row => row.Spec.Key),
            StringComparer.Ordinal);

        Rows.Clear();
        foreach (var spec in plan)
        {
            var row = new CheckValueViewRowViewModel(spec, selectedKeys.Contains(spec.Key), existingNames.Contains(spec.ViewName));
            row.PropertyChanged += OnRowPropertyChanged;
            Rows.Add(row);
        }

        UpdateSelectionState();
        UpdateEmptyState();
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CheckValueViewRowViewModel.IsSelected)) UpdateSelectionState();
    }

    private void UpdateSelectionState()
    {
        HasSelection = Rows.Any(row => row.IsSelected);
        HasExistingSelection = Rows.Any(row => row.IsSelected && row.HasView);
        OpenRowCommand.NotifyCanExecuteChanged();
    }

    private void UpdateEmptyState() => IsEmpty = Rows.Count == 0;

    /// <summary>
    ///     Marks the rows whose views now exist, so the table and the «Открыть виды» availability
    ///     follow the creation immediately.
    /// </summary>
    private void ApplyCreateOutcomes(IReadOnlyList<CheckViewOutcome> outcomes)
    {
        var outcomesByKey = outcomes.ToDictionary(outcome => outcome.Key);
        foreach (var row in Rows)
        {
            if (!outcomesByKey.TryGetValue(row.Spec.Key, out var outcome)) continue;

            row.StatusDetail = outcome.Message;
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
            if (!outcomesByKey.TryGetValue(row.Spec.Key, out var outcome)) continue;

            row.StatusDetail = outcome.Message;
            if (outcome.Status == CheckViewOutcomeStatus.Missing) row.HasView = false;
        }

        UpdateSelectionState();
    }
}
