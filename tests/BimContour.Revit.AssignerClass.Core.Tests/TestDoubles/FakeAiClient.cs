using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Tests.TestDoubles;

/// <summary>
///     An AI client that replays queued completion contents or errors, records every call and
///     tracks how many calls are in flight, so tests can observe the parallelism of the service.
/// </summary>
internal sealed class FakeAiClient : IAiClient
{
    private readonly object gate = new();
    private readonly Queue<FakeResponse> responses = new();
    private readonly List<AiRequest> requests = new();
    private int callCount;
    private int activeCalls;
    private int maxConcurrentCalls;

    /// <summary>How many calls the client received.</summary>
    public int CallCount => Volatile.Read(ref callCount);

    /// <summary>How many calls are executing right now.</summary>
    public int ActiveCalls => Volatile.Read(ref activeCalls);

    /// <summary>The highest value <see cref="ActiveCalls" /> reached during the run.</summary>
    public int MaxConcurrentCalls => Volatile.Read(ref maxConcurrentCalls);

    /// <summary>The requests of every call, in the order the client received them.</summary>
    public IReadOnlyList<AiRequest> Requests
    {
        get
        {
            lock (gate) return requests.ToArray();
        }
    }

    /// <summary>An optional action invoked at the start of every call, for cancellation scenarios.</summary>
    public Action? OnCall { get; set; }

    /// <summary>
    ///     An optional asynchronous hook awaited after the call is recorded and before the queued
    ///     response is produced. A blocking hook holds the call open, which makes the number of
    ///     simultaneously active calls observable and deterministic.
    /// </summary>
    public Func<int, CancellationToken, Task>? BeforeResponse { get; set; }

    public FakeAiClient EnqueueContent(string content)
    {
        lock (gate) responses.Enqueue(new FakeResponse(content, null));
        return this;
    }

    public FakeAiClient EnqueueError(Exception error)
    {
        lock (gate) responses.Enqueue(new FakeResponse(null, error));
        return this;
    }

    public async Task<AiResponse> CompleteAsync(AiRequest request, CancellationToken cancellationToken)
    {
        var callIndex = Interlocked.Increment(ref callCount);
        TrackActiveCalls(Interlocked.Increment(ref activeCalls));

        try
        {
            lock (gate) requests.Add(request);

            OnCall?.Invoke();

            var beforeResponse = BeforeResponse;
            if (beforeResponse is not null)
                await beforeResponse(callIndex, cancellationToken).ConfigureAwait(false);

            FakeResponse response;
            lock (gate)
            {
                if (responses.Count == 0) throw new InvalidOperationException("FakeAiClient has no queued response");
                response = responses.Dequeue();
            }

            if (response.Error is not null) throw response.Error;

            await Task.Yield();

            return new AiResponse
            {
                Choices = [new AiChoice { Message = new AiMessage("assistant", response.Content!) }]
            };
        }
        finally
        {
            Interlocked.Decrement(ref activeCalls);
        }
    }

    public Task<bool> IsReachableAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(true);
    }

    private void TrackActiveCalls(int active)
    {
        var observed = Volatile.Read(ref maxConcurrentCalls);

        while (active > observed)
        {
            var previous = Interlocked.CompareExchange(ref maxConcurrentCalls, active, observed);
            if (previous == observed) return;

            observed = previous;
        }
    }

    private sealed class FakeResponse
    {
        public FakeResponse(string? content, Exception? error)
        {
            Content = content;
            Error = error;
        }

        public string? Content { get; }

        public Exception? Error { get; }
    }
}
