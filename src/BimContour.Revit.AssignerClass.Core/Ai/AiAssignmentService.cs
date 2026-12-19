using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     Orchestrates one assignment run: splits the descriptors into batches, serves cached codes,
///     calls the AI client for the rest — up to <c>concurrency</c> batches at a time — reports progress
///     after every finished batch and returns what the run managed to classify. A stopped run is a
///     normal outcome, not a failure: the caller receives the assignments of the finished batches and
///     decides what to show. The service holds no per-run state, so concurrent runs need separate
///     instances only for their own progress sinks; the result cache itself is thread-safe.
/// </summary>
public sealed class AiAssignmentService
{
    private const double Temperature = 0;

    private readonly IAiClient _client;
    private readonly AiResultCache _cache;
    private readonly IProgress<AiProgress>? _progress;

    public AiAssignmentService(IAiClient client, AiResultCache cache, IProgress<AiProgress>? progress = null)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _progress = progress;
    }

    /// <summary>
    ///     Assigns a code to every descriptor. The result is aligned exactly with
    ///     <paramref name="descriptors" />; an element the AI did not cover gets <c>Code = null</c>.
    /// </summary>
    /// <param name="batchSize">How many elements one request carries.</param>
    /// <param name="concurrency">
    ///     How many requests may be in flight at once. One sends the batches strictly in order; a value
    ///     above the batch count is lowered to it, so a run never starts idle workers.
    /// </param>
    /// <param name="cancellationToken">
    ///     Stops the run. The call does not throw <see cref="OperationCanceledException" />: the returned
    ///     outcome carries the assignments of the batches that had already finished and
    ///     <see cref="AiAssignmentOutcome.IsCancelled" />.
    /// </param>
    public async Task<AiAssignmentOutcome> AssignAsync(
        IReadOnlyList<ElementDescriptor> descriptors,
        IReadOnlyList<ClassifierPosition> positions,
        string? projectContext,
        string contextVersion,
        string model,
        int batchSize,
        int concurrency,
        CancellationToken cancellationToken)
    {
        if (descriptors is null) throw new ArgumentNullException(nameof(descriptors));
        if (positions is null) throw new ArgumentNullException(nameof(positions));
        if (contextVersion is null) throw new ArgumentNullException(nameof(contextVersion));
        if (model is null) throw new ArgumentNullException(nameof(model));
        if (descriptors.Count == 0)
            return new AiAssignmentOutcome(Array.Empty<ElementCodeAssignment?>(), 0, 0, false);

        var validCodes = new HashSet<string>(
            positions.Select(position => position.Code.Trim()), StringComparer.Ordinal);

        // The stub is always a legal answer: the model returns it for an element that no position
        // describes (the element is outside the calculation scope).
        validCodes.Add(StubCodePlanner.DefaultCode);
        var cacheContextVersion = contextVersion + "|" + HashPositions(positions);
        var systemMessage = PromptBuilder.BuildSystemMessage(positions, projectContext);
        var batches = BatchSplitter.Split(descriptors, batchSize);
        var results = new ElementCodeAssignment?[descriptors.Count];
        var offsets = BuildOffsets(batches);
        var workers = ResolveWorkerCount(concurrency, batches.Count);
        var state = new RunState(batches.Count, descriptors.Count);

        using var run = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var tasks = new Task[workers];
        for (var worker = 0; worker < workers; worker++)
        {
            tasks[worker] = Task.Run(() => RunWorkerAsync(
                batches, offsets, results, systemMessage, validCodes, model, cacheContextVersion, state,
                run, run.Token));
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);

        var failure = state.Failure;
        if (failure is not null) failure.Throw();

        return new AiAssignmentOutcome(
            results, descriptors.Count, state.ProcessedElements, run.IsCancellationRequested);
    }

    /// <summary>The start of every batch inside the aligned result array.</summary>
    private static int[] BuildOffsets(IReadOnlyList<IReadOnlyList<ElementDescriptor>> batches)
    {
        var offsets = new int[batches.Count];

        for (var index = 1; index < batches.Count; index++)
            offsets[index] = offsets[index - 1] + batches[index - 1].Count;

        return offsets;
    }

    /// <summary>How many batch workers to start: never more than the batch count, never less than one.</summary>
    private static int ResolveWorkerCount(int concurrency, int batchCount)
    {
        if (concurrency < 1) return 1;
        return Math.Min(concurrency, Math.Max(batchCount, 1));
    }

    /// <summary>
    ///     One worker: takes the next unclaimed batch, assigns it and records the progress. A stopped
    ///     run or a failed batch ends the worker; the first failure stops the whole run, so the caller
    ///     never waits for requests that can no longer change the outcome.
    /// </summary>
    private async Task RunWorkerAsync(
        IReadOnlyList<IReadOnlyList<ElementDescriptor>> batches,
        int[] offsets,
        ElementCodeAssignment?[] results,
        AiMessage systemMessage,
        HashSet<string> validCodes,
        string model,
        string cacheContextVersion,
        RunState state,
        CancellationTokenSource run,
        CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var batchIndex = Interlocked.Increment(ref state.NextBatch) - 1;
            if (batchIndex >= batches.Count) return;

            try
            {
                await ProcessBatchAsync(
                        batches[batchIndex], offsets[batchIndex], systemMessage, validCodes, model,
                        cacheContextVersion, results, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                // The first failure wins: the other workers are stopped and their cancellation is
                // swallowed above, so the caller sees the original error.
                lock (state.FailureGate)
                {
                    state.Failure ??= ExceptionDispatchInfo.Capture(exception);
                }

                run.Cancel();
                return;
            }

            // The counters and the report share one critical section: two workers finishing at the
            // same time could otherwise take the counter values in one order and report them in the
            // other, and a consumer would see progress go backwards.
            lock (state.ProgressGate)
            {
                state.ProcessedElements += batches[batchIndex].Count;
                state.CompletedBatches++;

                // ProcessedElements counts every element of the finished batch, cached or requested,
                // because the caller treats a finished batch as covered by the run either way.
                _progress?.Report(new AiProgress(
                    state.CompletedBatches, batches.Count, state.ProcessedElements, state.TotalElements));
            }
        }
    }

    /// <summary>
    ///     Hashes the position set so that a changed classifier invalidates the cache even when the
    ///     caller keeps the same context version. Position order participates in the hash.
    /// </summary>
    private static string HashPositions(IReadOnlyList<ClassifierPosition> positions)
    {
        var builder = new StringBuilder();

        foreach (var position in positions)
        {
            AppendField(builder, position.Code);
            AppendField(builder, position.Description ?? string.Empty);
        }

        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(builder.ToString()));

        var hex = new StringBuilder(hash.Length * 2);
        foreach (var value in hash) hex.Append(value.ToString("x2", CultureInfo.InvariantCulture));

        return hex.ToString();
    }

    private static void AppendField(StringBuilder builder, string value)
    {
        builder.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value).Append('|');
    }

    private async Task ProcessBatchAsync(
        IReadOnlyList<ElementDescriptor> batch,
        int offset,
        AiMessage systemMessage,
        HashSet<string> validCodes,
        string model,
        string contextVersion,
        ElementCodeAssignment?[] results,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var pending = new List<ElementDescriptor>(batch.Count);
        var pendingIndexes = new List<int>(batch.Count);

        for (var index = 0; index < batch.Count; index++)
        {
            var descriptor = batch[index];
            var key = _cache.BuildKey(descriptor, contextVersion, model);

            // A cached code that the current classifier no longer knows is a miss: the assignment
            // would otherwise reach the write plan as an invalid code.
            if (_cache.TryGet(key, out var cachedCode) && validCodes.Contains(cachedCode))
            {
                results[offset + index] = new ElementCodeAssignment(descriptor.ElementId, cachedCode);
                continue;
            }

            pending.Add(descriptor);
            pendingIndexes.Add(offset + index);
        }

        if (pending.Count > 0)
        {
            await ResolvePendingAsync(
                    pending, pendingIndexes, systemMessage, validCodes, model, contextVersion, results,
                    cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task ResolvePendingAsync(
        IReadOnlyList<ElementDescriptor> pending,
        IReadOnlyList<int> resultIndexes,
        AiMessage systemMessage,
        HashSet<string> validCodes,
        string model,
        string contextVersion,
        ElementCodeAssignment?[] results,
        CancellationToken cancellationToken)
    {
        var parsed = await RequestWithRetryAsync(pending, systemMessage, validCodes, model, cancellationToken)
            .ConfigureAwait(false);

        ApplyAssignments(pending, resultIndexes, parsed, model, contextVersion, results);
    }

    /// <summary>Asks the model once, then once more when the response could not be read at all.</summary>
    private async Task<IReadOnlyList<ElementCodeAssignment>?> RequestWithRetryAsync(
        IReadOnlyList<ElementDescriptor> pending,
        AiMessage systemMessage,
        HashSet<string> validCodes,
        string model,
        CancellationToken cancellationToken)
    {
        var parsed = await RequestAssignmentsAsync(pending, systemMessage, validCodes, model, cancellationToken)
            .ConfigureAwait(false);

        return parsed ?? await RequestAssignmentsAsync(pending, systemMessage, validCodes, model, cancellationToken)
            .ConfigureAwait(false);
    }

    private void ApplyAssignments(
        IReadOnlyList<ElementDescriptor> pending,
        IReadOnlyList<int> resultIndexes,
        IReadOnlyList<ElementCodeAssignment>? parsed,
        string model,
        string contextVersion,
        ElementCodeAssignment?[] results)
    {
        var byElementId = new Dictionary<long, ElementCodeAssignment>();
        if (parsed is not null)
        {
            foreach (var assignment in parsed) byElementId[assignment.ElementId] = assignment;
        }

        for (var index = 0; index < pending.Count; index++)
        {
            var descriptor = pending[index];

            if (!byElementId.TryGetValue(descriptor.ElementId, out var assignment))
            {
                results[resultIndexes[index]] = new ElementCodeAssignment(descriptor.ElementId, null);
                continue;
            }

            var code = assignment.Code;
            if (code is null)
            {
                results[resultIndexes[index]] = new ElementCodeAssignment(descriptor.ElementId, null);
                continue;
            }

            results[resultIndexes[index]] = assignment;
            _cache.Store(_cache.BuildKey(descriptor, contextVersion, model), code);
        }
    }

    private async Task<IReadOnlyList<ElementCodeAssignment>?> RequestAssignmentsAsync(
        IReadOnlyList<ElementDescriptor> pending,
        AiMessage systemMessage,
        HashSet<string> validCodes,
        string model,
        CancellationToken cancellationToken)
    {
        AiMessage[] messages = [systemMessage, PromptBuilder.BuildUserMessage(pending)];
        var response = await _client
            .CompleteAsync(new AiRequest(model, messages, Temperature), cancellationToken)
            .ConfigureAwait(false);

        return AiResponseParser.Parse(ExtractContent(response), validCodes);
    }

    private static string ExtractContent(AiResponse? response)
    {
        var choices = response?.Choices;
        if (choices is null || choices.Count == 0) return string.Empty;

        return choices[0]?.Message?.Content ?? string.Empty;
    }

    /// <summary>
    ///     The counters and the first failure shared by the batch workers. <see cref="NextBatch" /> is a
    ///     field rather than a property because the workers claim batches through
    ///     <see cref="Interlocked" />, which needs a variable reference.
    /// </summary>
    private sealed class RunState
    {
        public RunState(int batchCount, int totalElements)
        {
            BatchCount = batchCount;
            TotalElements = totalElements;
        }

        public int BatchCount { get; }

        public int TotalElements { get; }

        public int NextBatch;

        public int CompletedBatches;

        public int ProcessedElements;

        public ExceptionDispatchInfo? Failure;

        public object FailureGate { get; } = new();

        public object ProgressGate { get; } = new();
    }
}
