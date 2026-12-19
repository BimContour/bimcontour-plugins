using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     The AI run of the «Выбор» tab: checks the marked types, drives
///     <see cref="AssignmentPipelineService" />, mirrors its progress into the status bar and hands
///     the outcome to the «Предпросмотр» tab. The pipeline owns the run flag and the cancellation
///     source; this view model only mirrors them into the command states, and «Собрать типы» is
///     blocked while a run is in flight. The run carries the instance ids of the marked types, so the
///     pipeline can expand a type's code onto every instance for the preview and the write plan.
/// </summary>
public sealed partial class SelectionTabViewModel
{
    private readonly AssignmentPipelineService _pipeline;
    private readonly PreviewTabViewModel _preview;

    private int _lastSkippedCount;
    private int _lastMissingParameterCount;

    /// <summary>The parameter the snapshot was collected against; a changed setting invalidates it.</summary>
    private string _snapshotParameterName = string.Empty;

    [ObservableProperty] private bool _isCollecting;

    /// <summary>The run coordinator, exposed so the view can bind its <c>IsRunning</c> flag.</summary>
    public AssignmentPipelineService Pipeline => _pipeline;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        if (!TryPrepareRun(out var descriptors, out var documentKey, out var instanceIdsByType)) return;

        SetStatus("Готовлю запрос…", StatusMessageType.Info);
        _progress.Show("Классификация ИИ", _uiApplication?.MainWindowHandle ?? IntPtr.Zero);
        _pipeline.Progress += OnProgress;
        _pipeline.Completed += OnCompleted;
        _pipeline.Notice += OnNotice;

        try
        {
            await _pipeline.RunAsync(
                descriptors, documentKey, _lastSkippedCount, _lastMissingParameterCount, instanceIdsByType);
        }
        catch (OperationCanceledException)
        {
            // The AI service reports a stop as an outcome with the finished batches; this branch
            // only covers a stop that lands before the batches start (while the context is read).
            SetStatus("Прогон остановлен.", StatusMessageType.Info);
            _progress.Close();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "AssignerClass: прогон ИИ не удался.");
            SetStatus($"Ошибка запуска: {exception.Message}", StatusMessageType.Error);
            _progress.Close();
        }
        finally
        {
            Unsubscribe();
        }
    }

    /// <summary>
    ///     Validates the checked rows and the document before a run; shows the reason and returns
    ///     <see langword="false" /> when the run must not start.
    /// </summary>
    private bool TryPrepareRun(
        out IReadOnlyList<ElementDescriptor> descriptors,
        out string documentKey,
        out IReadOnlyDictionary<string, IReadOnlyList<long>> instanceIdsByType)
    {
        descriptors = Array.Empty<ElementDescriptor>();
        documentKey = string.Empty;
        instanceIdsByType = new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal);

        // A queued collection would replace the rows (and their descriptors) under the run.
        if (IsCollecting)
        {
            SetStatus("Дождитесь окончания сбора типов.", StatusMessageType.Error);
            return false;
        }

        var rows = AllRows.Where(row => row.IsSelected).ToList();
        if (rows.Count == 0)
        {
            SetStatus("Отметьте типы, которые нужно классифицировать.", StatusMessageType.Error);
            return false;
        }

        if (!TryGetRunDocument(out documentKey)) return false;
        if (!IsSnapshotParameterCurrent()) return false;

        descriptors = rows.Select(row => row.Descriptor).ToList();

        // The AI classifies a type once, but the preview and the write plan work with its instances:
        // the snapshot's instance ids travel with the run so the pipeline can expand the code.
        var ids = new Dictionary<string, IReadOnlyList<long>>(rows.Count, StringComparer.Ordinal);
        foreach (var row in rows) ids[row.Descriptor.TypeId] = row.InstanceIds;
        instanceIdsByType = ids;

        return true;
    }

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<long>> EmptyInstanceIds =
        new Dictionary<string, IReadOnlyList<long>>(StringComparer.Ordinal);

    /// <summary>
    ///     The rows come from the snapshot document; running them against another document would
    ///     classify ids that mean something else there, and the preview would later write to them.
    /// </summary>
    private bool TryGetRunDocument(out string documentKey)
    {
        documentKey = string.Empty;
        var key = ActiveDocumentKey;
        if (key is null)
        {
            SetStatus("Откройте документ, чтобы запустить назначение.", StatusMessageType.Error);
            return false;
        }

        if (!string.Equals(SourceDocumentKey, key, StringComparison.Ordinal))
        {
            SetStatus("Снимок собран в другом документе — соберите типы заново.", StatusMessageType.Error);
            return false;
        }

        documentKey = key;
        return true;
    }

    /// <summary>
    ///     The snapshot carries the codes of the parameter it was read with. A changed parameter
    ///     would classify and write a different field, so the snapshot has to be rebuilt first.
    /// </summary>
    private bool IsSnapshotParameterCurrent()
    {
        var parameterName = _settings.Load().ParameterName ?? string.Empty;
        if (string.Equals(_snapshotParameterName, parameterName, StringComparison.Ordinal)) return true;

        SetStatus(
            $"Параметр изменился с «{_snapshotParameterName}» на «{parameterName}» — " +
            "пересоберите типы.",
            StatusMessageType.Error);
        return false;
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _pipeline.Cancel();

    private bool CanRun() => !_pipeline.IsRunning && !IsCollecting && !_preview.IsWriting;

    private bool CanCollect() => !_pipeline.IsRunning && !IsCollecting;

    private bool CanCancel() => _pipeline.IsRunning;

    // The pipeline already raises Progress on the UI thread; wrapping it again here would double the
    // marshalling.
    private void OnProgress(AiProgress progress)
    {
        // The run counts classification units, and a unit is an element type: the progress must not
        // read as a wrong element count.
        var message = $"Пакет {progress.BatchIndex}/{progress.BatchCount}, " +
                      $"типов {progress.ProcessedElements}/{progress.TotalElements}";

        _progress.Report(message, progress.ProcessedElements, progress.TotalElements);
        SetStatus(message + "…", StatusMessageType.Info);
    }

    private void OnNotice(string message) => SetStatus(message, StatusMessageType.Info);

    // The pipeline raises Completed synchronously from the awaited run: closing here covers the
    // successful path, while the catch branches of RunAsync cover a cancelled or failed run. Close
    // is idempotent, so a window closed by hand does not conflict with it.
    private void OnCompleted(AssignmentRunResult result)
    {
        Unsubscribe();
        _preview.SetAssignments(result);
        SetStatus(Summary(result), result.Error is null ? StatusMessageType.Info : StatusMessageType.Error);
        _progress.Close();
    }

    private void Unsubscribe()
    {
        _pipeline.Progress -= OnProgress;
        _pipeline.Completed -= OnCompleted;
        _pipeline.Notice -= OnNotice;
    }

    private static string Summary(AssignmentRunResult result)
    {
        if (result.Error is not null) return result.Error;

        var counts =
            $"назначено {result.AssignedCount}, без назначения {result.UnassignedCount}, " +
            $"пропущено {result.SkippedCount}" +
            (result.MissingParameterCount > 0
                ? $", без параметра кода {result.MissingParameterCount}."
                : ".");

        if (result.WasStopped)
        {
            return $"Остановлено: классифицировано {result.ProcessedCount} из {result.TotalCount} " +
                   $"элементов (типов {result.ProcessedUnitCount} из {result.UnitCount}); {counts}";
        }

        return $"Классифицировано: {result.UnitCount} типов на {result.TotalCount} " +
               $"элементов; {counts}";
    }

    /// <summary>Mirrors the pipeline's run flag into the command availability.</summary>
    private void OnPipelinePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AssignmentPipelineService.IsRunning)) return;

        // The flag is raised on the worker thread that finishes the run; during shutdown the
        // dispatcher must not be used anymore.
        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished) return;

        _dispatcher.InvokeIfNeeded(NotifyRunCommandsChanged);
    }

    /// <summary>Mirrors the preview's write flag into <see cref="CanRun" />.</summary>
    private void OnPreviewPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PreviewTabViewModel.IsWriting)) return;

        _dispatcher.InvokeIfNeeded(NotifyRunCommandsChanged);
    }

    private void NotifyRunCommandsChanged()
    {
        RunCommand.NotifyCanExecuteChanged();
        CollectCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsCollectingChanged(bool value) => NotifyRunCommandsChanged();
}
