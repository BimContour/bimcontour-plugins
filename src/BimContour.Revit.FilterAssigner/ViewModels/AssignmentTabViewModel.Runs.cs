using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Models;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>
///     The run half of the assignment tab: the single run from the form and the batch run from the
///     presets tab share one external-event action and one progress window, and report back one result.
/// </summary>
public sealed partial class AssignmentTabViewModel
{
    /// <summary>
    ///     Applies several stored presets in one run, without loading them into the form. The presets
    ///     are applied in the order they arrive; a preset the engine refuses is reported in the
    ///     results summary and does not stop the rest.
    /// </summary>
    public void ApplyBatch(IReadOnlyList<AssignmentConfiguration> configurations)
    {
        if (configurations.Count == 0) return;

        if (IsApplying)
        {
            SetStatus("Дождитесь завершения текущего назначения.", StatusMessageType.Info);
            return;
        }

        StartRuns(configurations, batch: true);
    }

    /// <summary>
    ///     Applies the configurations on the Revit thread: one progress window, one external event,
    ///     each configuration in its own engine transaction. The form is only read here to pass the
    ///     already-built configuration; document access happens exclusively inside the posted action.
    /// </summary>
    private void StartRuns(IReadOnlyList<AssignmentConfiguration> configurations, bool batch)
    {
        if (_uiApplication is null) return;

        var uiApplication = _uiApplication;
        var count = configurations.Count;
        var settings = _settingsStore.Load();

        if (batch)
            _logger.LogInformation("FilterAssigner: пакетное назначение пресетов — {Count}.", count);
        else
            _logger.LogInformation("Запуск назначения «{Name}» из окна.", configurations[0].Name);

        IsApplying = true;
        _progress.Show(batch ? "Пакетное назначение пресетов" : "Назначение параметров", uiApplication.MainWindowHandle);

        _revit.Post(() =>
        {
            try
            {
                var uiDocument = uiApplication.ActiveUIDocument
                    ?? throw new InvalidOperationException("Нет активного документа.");

                var presets = new List<PresetRunResult>(count);
                for (var index = 0; index < count; index++)
                {
                    var configuration = configurations[index];
                    // The batch message says which preset the counters belong to; the single run
                    // keeps the plain engine messages it always had.
                    var prefix = batch ? $"[{index + 1}/{count}] «{configuration.Name}»: " : string.Empty;
                    Action<ProgressReport> report = item =>
                        _progress.Report(prefix + item.Message, item.Processed, item.Total);

                    try
                    {
                        var result = _engine.Apply(uiDocument.Document, configuration, settings, report);
                        presets.Add(new PresetRunResult(configuration.Name, result, null));
                    }
                    catch (Exception exception) when (batch)
                    {
                        // A batch is isolated per preset: an unusable configuration is reported in
                        // the summary and the next one still runs. A single run keeps its old
                        // run-level failure path below.
                        _logger.LogError(exception, "FilterAssigner: пресет «{Name}» не применён.", configuration.Name);
                        presets.Add(new PresetRunResult(configuration.Name, null, exception.Message));
                    }
                }

                var run = new AssignmentRunResult(presets);
                _dispatcher.InvokeIfNeeded(() =>
                {
                    SetStatus(DescribeRun(presets, batch), StatusMessageType.Info);
                    AssignmentCompleted?.Invoke(run);
                });
            }
            catch (Exception exception)
            {
                // The lambda runs outside the try around BeginInvoke: guard it on its own. For a
                // single run this is exactly the old failure status; for a batch it is a run-level
                // failure (for example, no active document).
                _logger.LogError(exception, "Failed to apply the assignment.");
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus($"Не удалось назначить: {exception.Message}", StatusMessageType.Error));
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsApplying = false);
            }
        });
    }

    /// <summary>
    ///     The status line of a finished run: a single run keeps its existing wording, a batch run
    ///     aggregates the counters and counts refused presets as errors.
    /// </summary>
    private static string DescribeRun(IReadOnlyList<PresetRunResult> presets, bool batch)
    {
        if (!batch && presets[0].Result is { } single) return DescribeResult(single);

        var applied = presets.Sum(preset => preset.Result?.AppliedCount ?? 0);
        var writtenToType = presets.Sum(preset => preset.Result?.WrittenToTypeCount ?? 0);
        var unchanged = presets.Sum(preset => preset.Result?.UnchangedCount ?? 0);
        var errors = presets.Sum(preset => preset.Result?.FailedCount ?? 0)
                     + presets.Count(preset => preset.Error is not null);
        return $"Пакетно: пресетов {presets.Count}, записано {applied}, в тип {writtenToType}, " +
               $"без изменений {unchanged}, ошибок {errors}.";
    }

    /// <summary>The one-line summary of a single run, kept exactly as it was before batch mode.</summary>
    private static string DescribeResult(AssignmentResult result) =>
        $"Элементов: {result.TotalMatched}, записано: {result.AppliedCount}, " +
        $"преобразовано: {result.ConvertedCount}, в тип: {result.WrittenToTypeCount}, " +
        $"без изменений: {result.UnchangedCount}, ошибок: {result.FailedCount}.";
}
