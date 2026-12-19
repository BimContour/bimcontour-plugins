using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Library;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     Runs one AI assignment pass from the «Выбор» tab: assembles the per-document project context,
///     calls the batched AI service and reports progress and the outcome on the UI thread. The code is
///     a type parameter, so the AI classifies element types while the result is expanded back onto
///     every instance of each classified type — the preview and the write plan work with instances.
///     The context version is a hash of the document key, the serialized positions and the context
///     text itself, so documents never share assignments and an edited file invalidates them without
///     relying on file timestamps (see <c>AssignmentPipelineService.Context.cs</c>). The service owns
///     the run's cancellation source: <see cref="Cancel" /> stops the run from the «Остановить»
///     button and from plugin shutdown. A stopped run is not an error: the outcome carries what was
///     classified before the stop, and the caller shows and writes those elements.
/// </summary>
public sealed partial class AssignmentPipelineService : INotifyPropertyChanged
{
    private const string NoPositionsError =
        "Не применён набор позиций: отметьте коды на вкладке „Коды“ и нажмите „Применить набор“";

    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly WorkingSetService _workingSet;
    private readonly ProjectContextStore _contextStore;
    private readonly AiResultCache _cache;
    private readonly ILogger<AssignmentPipelineService> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private CancellationTokenSource? _runCts;
    private string? _lastDocumentKey;
    private bool _isRunning;

    public AssignmentPipelineService(
        JsonSettingsStore<AppSettings> settings,
        WorkingSetService workingSet,
        ProjectContextStore contextStore,
        AiResultCache cache,
        ILogger<AssignmentPipelineService> logger)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _workingSet = workingSet ?? throw new ArgumentNullException(nameof(workingSet));
        _contextStore = contextStore ?? throw new ArgumentNullException(nameof(contextStore));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Raised on the UI thread after every run, successful or failed.</summary>
    public event Action<AssignmentRunResult>? Completed;

    /// <summary>Raised on the UI thread after every finished batch.</summary>
    public event Action<AiProgress>? Progress;

    /// <summary>
    ///     Raised on the UI thread for a run-level notice that is not tied to a batch, such as the
    ///     single-request mode falling back to batching on a model over the size limit.
    /// </summary>
    public event Action<string>? Notice;

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    ///     Whether a run is in progress. This is the single source of the flag: the view binds to it
    ///     and the view model only mirrors it into its command states. WPF marshals a scalar property
    ///     change raised on the worker thread that finishes the run.
    /// </summary>
    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (_isRunning == value) return;

            _isRunning = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRunning)));
        }
    }

    /// <summary>
    ///     Cancels the run in progress; a no-op when none is active. Called by the «Остановить»
    ///     button and on plugin shutdown, so a run never outlives the session.
    /// </summary>
    public void Cancel()
    {
        var cts = Interlocked.Exchange(ref _runCts, null);
        if (cts is null) return;

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The run finished between the exchange and the cancel.
        }
    }

    /// <summary>
    ///     Runs the AI over the selected element types for <paramref name="documentKey" />. Provider
    ///     failures arrive through <see cref="Completed" /> with
    ///     <see cref="AssignmentRunResult.Error" /> set; a run stopped by the user also completes, with
    ///     <see cref="AssignmentRunResult.WasStopped" /> set and the classified instances in
    ///     <see cref="AssignmentRunResult.Assignments" />.
    /// </summary>
    /// <param name="skippedCount">
    ///     How many collected elements could not be read; carried into the result summary.
    /// </param>
    /// <param name="missingParameterCount">
    ///     How many collected elements were left out because their type has no writable code parameter.
    /// </param>
    /// <param name="instanceIdsByType">
    ///     The instance ids of each selected type: the type's code is expanded onto them, so the
    ///     preview and the write plan work per element while the AI classifies the type once.
    /// </param>
    public async Task RunAsync(
        IReadOnlyList<ElementDescriptor> descriptors,
        string documentKey,
        int skippedCount,
        int missingParameterCount,
        IReadOnlyDictionary<string, IReadOnlyList<long>> instanceIdsByType)
    {
        if (descriptors is null) throw new ArgumentNullException(nameof(descriptors));
        if (instanceIdsByType is null) throw new ArgumentNullException(nameof(instanceIdsByType));
        if (string.IsNullOrWhiteSpace(documentKey))
            throw new ArgumentException("Document key is required", nameof(documentKey));

        using var cts = new CancellationTokenSource();
        Interlocked.Exchange(ref _runCts, cts);
        IsRunning = true;

        try
        {
            await ExecuteAsync(
                    descriptors, documentKey, skippedCount, missingParameterCount, instanceIdsByType, cts.Token)
                .ConfigureAwait(false);
        }
        finally
        {
            Interlocked.CompareExchange(ref _runCts, null, cts);
            IsRunning = false;
        }
    }

    private async Task ExecuteAsync(
        IReadOnlyList<ElementDescriptor> descriptors,
        string documentKey,
        int skippedCount,
        int missingParameterCount,
        IReadOnlyDictionary<string, IReadOnlyList<long>> instanceIdsByType,
        CancellationToken cancellationToken)
    {
        DropCacheOnDocumentChange(documentKey);

        var settings = _settings.Load();
        var positions = _workingSet.Positions;
        var totalInstanceCount = SumInstances(descriptors, instanceIdsByType);

        // An empty working set or nothing to classify finishes the run before the context files
        // are read: neither the disk nor the provider is touched.
        if (positions.Count == 0)
        {
            Complete(new AssignmentRunResult(
                Array.Empty<(ElementDescriptor Descriptor, string? Code)>(), skippedCount,
                settings.ParameterName, NoPositionsError, documentKey,
                missingParameterCount: missingParameterCount));
            return;
        }

        if (descriptors.Count == 0)
        {
            Complete(new AssignmentRunResult(
                Array.Empty<(ElementDescriptor Descriptor, string? Code)>(), skippedCount,
                settings.ParameterName, documentKey: documentKey,
                missingParameterCount: missingParameterCount,
                totalCount: totalInstanceCount));
            return;
        }

        // The collected rows are types, so each descriptor is one classification unit; the outcome
        // is expanded back onto the type's instances when the run completes.
        var units = ClassificationUnits.Build(descriptors, byType: true);

        // Reading and hashing the context is disk work; it must not block the UI thread that raised
        // the run command. The positions participate in the context version, so an edited set never
        // reuses a cached assignment of the previous one.
        var context = await Task.Run(
                () => LoadContext(documentKey, positions, cancellationToken),
                cancellationToken)
            .ConfigureAwait(false);

        var batchSize = ResolveBatchSize(settings, totalInstanceCount, units.Count);

        var (outcome, error) = await RequestAssignmentsAsync(
                BuildUnitDescriptors(units), positions, context.ProjectContext, context.Version,
                settings, batchSize, ResolveConcurrency(settings), cancellationToken)
            .ConfigureAwait(false);

        CompleteRun(
            descriptors, units, outcome, error, skippedCount, missingParameterCount,
            instanceIdsByType, documentKey, settings.ParameterName);
    }

    /// <summary>The descriptors sent to the AI: one per classification unit, that is, per type.</summary>
    private static IReadOnlyList<ElementDescriptor> BuildUnitDescriptors(
        IReadOnlyList<ClassificationUnit> units)
    {
        var descriptors = new List<ElementDescriptor>(units.Count);
        foreach (var unit in units) descriptors.Add(unit.Representative);

        return descriptors;
    }

    /// <summary>
    ///     How many AI requests the run keeps in flight: a hand-edited settings.json can hold any
    ///     number, so the value is clamped to the supported range instead of failing the run.
    /// </summary>
    private static int ResolveConcurrency(AppSettings settings)
    {
        var concurrency = settings.AiConcurrency;
        if (concurrency < 1) return 1;
        return concurrency > AppSettings.MaxAiConcurrency ? AppSettings.MaxAiConcurrency : concurrency;
    }

    /// <summary>
    ///     The request size for this run. A small model goes out as one request covering every unit,
    ///     so the progress is one batch; a large model, or a small one that still exceeds the element
    ///     limit, keeps the configured batching. The small-model limit stays element-based: it
    ///     describes the model size, not the number of its types. The overflow is reported through
    ///     <see cref="Notice" />.
    /// </summary>
    private int ResolveBatchSize(AppSettings settings, int eligibleInstanceCount, int unitCount)
    {
        if (settings.ModelSizeMode != ModelSizeMode.Small) return settings.BatchSize;

        if (eligibleInstanceCount <= AppSettings.SmallModelElementLimit) return Math.Max(unitCount, 1);

        InvokeOnUiThread(() => Notice?.Invoke("Модель больше 10 000 — применён пакетный режим"));
        return settings.BatchSize;
    }

    private void DropCacheOnDocumentChange(string documentKey)
    {
        // Assignments are document-local: a run over another document must not reuse the previous
        // document's cached codes, so the session-wide cache is dropped when the document changes.
        if (string.Equals(_lastDocumentKey, documentKey, StringComparison.Ordinal)) return;

        _cache.Clear();
        _lastDocumentKey = documentKey;
    }

    private void CompleteRun(
        IReadOnlyList<ElementDescriptor> descriptors,
        IReadOnlyList<ClassificationUnit> units,
        AiAssignmentOutcome? outcome,
        string? error,
        int skippedCount,
        int missingParameterCount,
        IReadOnlyDictionary<string, IReadOnlyList<long>> instanceIdsByType,
        string documentKey,
        string parameterName)
    {
        if (error is not null || outcome is null)
        {
            Complete(new AssignmentRunResult(
                Array.Empty<(ElementDescriptor Descriptor, string? Code)>(), skippedCount,
                parameterName, error ?? "ИИ не вернул результат.", documentKey,
                missingParameterCount: missingParameterCount,
                unitCount: units.Count));
            return;
        }

        // The outcome is aligned with the units by position. A full run must cover every unit: a short
        // list would silently shift codes onto the wrong types.
        if (!outcome.IsCancelled &&
            (!outcome.IsComplete || outcome.Assignments.Count != units.Count))
        {
            _logger.LogError(
                "AssignerClass: ИИ вернул {Count} назначений вместо {Expected}.",
                outcome.Assignments.Count,
                units.Count);
            Complete(new AssignmentRunResult(
                Array.Empty<(ElementDescriptor Descriptor, string? Code)>(), skippedCount,
                parameterName,
                $"ИИ вернул {outcome.Assignments.Count} назначений вместо {units.Count} — " +
                "результаты не применены.",
                documentKey,
                missingParameterCount: missingParameterCount,
                unitCount: units.Count));
            return;
        }

        // A stopped run has no entries for the units whose batch never finished: their instances stay
        // out of the preview, while the finished types are expanded onto every instance.
        var expansion = ClassificationUnits.Expand(descriptors, units, outcome.Assignments, byType: true);
        var assignments = ExpandToInstances(expansion.Assignments, instanceIdsByType, out var processedInstances);
        var totalInstances = SumInstances(descriptors, instanceIdsByType);

        Complete(new AssignmentRunResult(
            assignments, skippedCount,
            parameterName, documentKey: documentKey,
            wasStopped: outcome.IsCancelled,
            processedCount: processedInstances,
            totalCount: totalInstances,
            unitCount: units.Count,
            processedUnitCount: expansion.ProcessedUnits,
            missingParameterCount: missingParameterCount));
    }

    /// <summary>
    ///     Expands a pair per classified type into a pair per instance of that type. The preview groups
    ///     the instances back into type rows, while the write plan needs every instance id: a type
    ///     duplicate reassigns all of them.
    /// </summary>
    private static IReadOnlyList<(ElementDescriptor Descriptor, string? Code)> ExpandToInstances(
        IReadOnlyList<(ElementDescriptor Descriptor, string? Code)> typeAssignments,
        IReadOnlyDictionary<string, IReadOnlyList<long>> instanceIdsByType,
        out int processedInstances)
    {
        var pairs = new List<(ElementDescriptor Descriptor, string? Code)>(typeAssignments.Count);
        processedInstances = 0;

        foreach (var (descriptor, code) in typeAssignments)
        {
            if (!instanceIdsByType.TryGetValue(descriptor.TypeId, out var ids) || ids.Count == 0)
            {
                pairs.Add((descriptor, code));
                processedInstances++;
                continue;
            }

            processedInstances += ids.Count;
            foreach (var instanceId in ids)
                pairs.Add((ElementDescriptor.ForInstanceOf(descriptor, instanceId), code));
        }

        return pairs;
    }

    /// <summary>How many instances the descriptors cover.</summary>
    private static int SumInstances(
        IReadOnlyList<ElementDescriptor> descriptors,
        IReadOnlyDictionary<string, IReadOnlyList<long>> instanceIdsByType)
    {
        var total = 0;

        foreach (var descriptor in descriptors)
            total += CountInstances(descriptor.TypeId, instanceIdsByType);

        return total;
    }

    private static int CountInstances(
        string typeId,
        IReadOnlyDictionary<string, IReadOnlyList<long>> instanceIdsByType) =>
        instanceIdsByType.TryGetValue(typeId, out var ids) && ids.Count > 0 ? ids.Count : 1;

    private void Complete(AssignmentRunResult result) =>
        InvokeOnUiThread(() => Completed?.Invoke(result));

    /// <summary>
    ///     Marshals an event onto the UI thread. During Revit shutdown the dispatcher is already
    ///     gone, and a run that finishes then must not throw on a worker thread.
    /// </summary>
    private void InvokeOnUiThread(Action action)
    {
        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished) return;

        _dispatcher.InvokeIfNeeded(action);
    }
}
