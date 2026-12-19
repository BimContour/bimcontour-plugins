using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Tests.TestDoubles;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class AiAssignmentServiceTests
{
    private const string Model = "deepseek-flash";
    private const string ContextVersion = "context-v1";
    private const string WallsCode = "21.02.01";
    private const string DoorsCode = "30.01.01";

    private static readonly TimeSpan BarrierTimeout = TimeSpan.FromSeconds(10);

    private static readonly ClassifierPosition[] Positions =
    [
        new(WallsCode, "Стены"),
        new(DoorsCode, "Двери")
    ];

    [Test]
    public async Task EmptyInput_ReturnsCompleteOutcomeWithoutCalls()
    {
        var client = new FakeAiClient();
        var service = new AiAssignmentService(client, new AiResultCache());

        var outcome = await RunAsync(service, [], batchSize: 5, concurrency: 3);

        await Assert.That(outcome.Assignments.Count).IsEqualTo(0);
        await Assert.That(outcome.TotalElements).IsEqualTo(0);
        await Assert.That(outcome.ProcessedElements).IsEqualTo(0);
        await Assert.That(outcome.IsCancelled).IsFalse();
        await Assert.That(outcome.IsComplete).IsTrue();
        await Assert.That(client.CallCount).IsEqualTo(0);
    }

    [Test]
    public async Task TwentyDescriptorsWithBatchSizeFive_MakeFourCalls()
    {
        var descriptors = Enumerable.Range(1, 20).Select(id => Descriptor(id)).ToArray();
        var content = Assignments(descriptors.Select(descriptor => (descriptor.ElementId, WallsCode)).ToArray());
        var client = new FakeAiClient();
        for (var call = 0; call < 4; call++) client.EnqueueContent(content);
        var service = new AiAssignmentService(client, new AiResultCache());

        var outcome = await RunAsync(service, descriptors, batchSize: 5, concurrency: 2);

        await Assert.That(client.CallCount).IsEqualTo(4);
        await Assert.That(outcome.Assignments.Count).IsEqualTo(20);
        await Assert.That(outcome.ProcessedElements).IsEqualTo(20);
        await Assert.That(outcome.IsComplete).IsTrue();

        foreach (var request in client.Requests)
        {
            await Assert.That(CountElementRows(request.Messages[1].Content)).IsEqualTo(5);
        }
    }

    [Test]
    public async Task SameContext_SecondRunServesEverythingFromCache()
    {
        var descriptors = Enumerable.Range(1, 3).Select(id => Descriptor(id)).ToArray();
        var cache = new AiResultCache();
        var firstClient = new FakeAiClient().EnqueueContent(
            Assignments((1, WallsCode), (2, DoorsCode), (3, WallsCode)));

        var first = await RunAsync(new AiAssignmentService(firstClient, cache), descriptors, 5, 2);

        var secondClient = new FakeAiClient();
        var second = await RunAsync(new AiAssignmentService(secondClient, cache), descriptors, 5, 2);

        await Assert.That(firstClient.CallCount).IsEqualTo(1);
        await Assert.That(secondClient.CallCount).IsEqualTo(0);
        await Assert.That(first.IsComplete).IsTrue();
        await Assert.That(second.IsComplete).IsTrue();
        await Assert.That(second.ProcessedElements).IsEqualTo(3);

        for (var index = 0; index < first.Assignments.Count; index++)
        {
            await Assert.That(second.Assignments[index]!.ElementId).IsEqualTo(first.Assignments[index]!.ElementId);
            await Assert.That(second.Assignments[index]!.Code).IsEqualTo(first.Assignments[index]!.Code);
        }
    }

    [Test]
    public async Task ChangedPositions_SameContextVersion_MissesTheCache()
    {
        ElementDescriptor[] descriptors = [Descriptor(1)];
        var cache = new AiResultCache();
        var firstClient = new FakeAiClient().EnqueueContent(Assignments((1, WallsCode)));

        await RunAsync(new AiAssignmentService(firstClient, cache), descriptors, 5, 1);

        ClassifierPosition[] changedPositions =
        [
            new(WallsCode, "Стены несущие"),
            new(DoorsCode, "Двери")
        ];

        var secondClient = new FakeAiClient().EnqueueContent(Assignments((1, WallsCode)));
        var second = await new AiAssignmentService(secondClient, cache).AssignAsync(
            descriptors, changedPositions, null, ContextVersion, Model, 5, 1, CancellationToken.None);

        await Assert.That(secondClient.CallCount).IsGreaterThan(0);
        await Assert.That(second.Assignments[0]!.Code).IsEqualTo(WallsCode);
    }

    [Test]
    public async Task ChangedModel_MissesTheCache()
    {
        ElementDescriptor[] descriptors = [Descriptor(1)];
        var cache = new AiResultCache();
        var firstClient = new FakeAiClient().EnqueueContent(Assignments((1, WallsCode)));
        await RunAsync(new AiAssignmentService(firstClient, cache), descriptors, 5, 1);

        var secondClient = new FakeAiClient().EnqueueContent(Assignments((1, DoorsCode)));
        var second = await new AiAssignmentService(secondClient, cache).AssignAsync(
            descriptors, Positions, null, ContextVersion, "another-model", 5, 1, CancellationToken.None);

        await Assert.That(secondClient.CallCount).IsEqualTo(1);
        await Assert.That(second.Assignments[0]!.Code).IsEqualTo(DoorsCode);
    }

    [Test]
    public async Task Progress_IsMonotonicAndEndsAtTotal()
    {
        const int total = 12;
        var descriptors = Enumerable.Range(1, total).Select(id => Descriptor(id)).ToArray();
        var content = Assignments(descriptors.Select(descriptor => (descriptor.ElementId, WallsCode)).ToArray());
        var client = new FakeAiClient();
        for (var call = 0; call < 3; call++) client.EnqueueContent(content);
        var progress = new CollectingProgress();
        var service = new AiAssignmentService(client, new AiResultCache(), progress);

        var outcome = await RunAsync(service, descriptors, batchSize: 5, concurrency: 1);

        await Assert.That(outcome.IsComplete).IsTrue();
        await Assert.That(progress.Items.Count).IsEqualTo(3);
        await Assert.That(progress.Items[0].BatchIndex).IsEqualTo(1);
        await Assert.That(progress.Items[0].BatchCount).IsEqualTo(3);
        await Assert.That(progress.Items[0].ProcessedElements).IsEqualTo(5);
        await Assert.That(progress.Items[1].ProcessedElements).IsEqualTo(10);
        await Assert.That(progress.Items[2].ProcessedElements).IsEqualTo(total);

        for (var index = 1; index < progress.Items.Count; index++)
        {
            await Assert.That(progress.Items[index].ProcessedElements)
                .IsGreaterThan(progress.Items[index - 1].ProcessedElements);
        }

        await Assert.That(progress.Items[^1].TotalElements).IsEqualTo(total);
        await Assert.That(progress.Items[^1].BatchIndex).IsEqualTo(progress.Items[^1].BatchCount);
    }

    [Test]
    public async Task PreCancelledToken_ReturnsCancelledOutcomeWithoutCalls()
    {
        var client = new FakeAiClient();
        var service = new AiAssignmentService(client, new AiResultCache());
        using var source = new CancellationTokenSource();
        source.Cancel();

        var outcome = await RunAsync(service, [Descriptor(1)], batchSize: 5, concurrency: 3, source.Token);

        await Assert.That(client.CallCount).IsEqualTo(0);
        await Assert.That(outcome.IsCancelled).IsTrue();
        await Assert.That(outcome.IsComplete).IsFalse();
        await Assert.That(outcome.TotalElements).IsEqualTo(1);
        await Assert.That(outcome.ProcessedElements).IsEqualTo(0);
        await Assert.That(outcome.Assignments[0]).IsNull();
    }

    [Test]
    public async Task CancelledBetweenBatches_ReturnsPartialOutcomeWithoutException()
    {
        using var source = new CancellationTokenSource();
        var client = new FakeAiClient { OnCall = source.Cancel };
        client.EnqueueContent(Assignments((1, WallsCode)));
        var descriptors = Enumerable.Range(1, 3).Select(id => Descriptor(id)).ToArray();
        var service = new AiAssignmentService(client, new AiResultCache());

        var outcome = await RunAsync(service, descriptors, batchSize: 1, concurrency: 1, source.Token);

        await Assert.That(client.CallCount).IsEqualTo(1);
        await Assert.That(outcome.IsCancelled).IsTrue();
        await Assert.That(outcome.IsComplete).IsFalse();
        await Assert.That(outcome.ProcessedElements).IsEqualTo(1);
        await Assert.That(outcome.Assignments[0]).IsNotNull();
        await Assert.That(outcome.Assignments[0]!.Code).IsEqualTo(WallsCode);
        await Assert.That(outcome.Assignments[1]).IsNull();
        await Assert.That(outcome.Assignments[2]).IsNull();
    }

    [Test]
    public async Task CancelledRun_KeepsFinishedBatchesInCache()
    {
        using var source = new CancellationTokenSource();
        var firstClient = new FakeAiClient { OnCall = source.Cancel };
        firstClient.EnqueueContent(Assignments((1, WallsCode)));
        var descriptors = Enumerable.Range(1, 3).Select(id => Descriptor(id)).ToArray();
        var cache = new AiResultCache();

        var first = await RunAsync(new AiAssignmentService(firstClient, cache), descriptors, 1, 1, source.Token);

        await Assert.That(first.IsCancelled).IsTrue();
        await Assert.That(first.ProcessedElements).IsEqualTo(1);
        await Assert.That(cache.Count).IsEqualTo(1);

        var secondClient = new FakeAiClient()
            .EnqueueContent(Assignments((2, DoorsCode), (3, WallsCode)));
        var second = await RunAsync(new AiAssignmentService(secondClient, cache), descriptors, 5, 1);

        await Assert.That(secondClient.CallCount).IsEqualTo(1);
        await Assert.That(CountElementRows(secondClient.Requests[0].Messages[1].Content)).IsEqualTo(2);
        await Assert.That(second.IsComplete).IsTrue();
        await Assert.That(second.ProcessedElements).IsEqualTo(3);
        await Assert.That(second.Assignments[0]!.Code).IsEqualTo(WallsCode);
        await Assert.That(second.Assignments[1]!.Code).IsEqualTo(DoorsCode);
        await Assert.That(second.Assignments[2]!.Code).IsEqualTo(WallsCode);
        await Assert.That(cache.Count).IsEqualTo(3);
    }

    [Test]
    public async Task ParallelRun_StartsConcurrentCallsAndKeepsInputOrder()
    {
        const int total = 12;
        var descriptors = Enumerable.Range(1, total).Select(id => Descriptor(id)).ToArray();
        var content = Assignments(descriptors.Select(descriptor => (descriptor.ElementId, CodeFor(descriptor.ElementId))).ToArray());
        var client = new FakeAiClient();
        for (var call = 0; call < 6; call++) client.EnqueueContent(content);
        var service = new AiAssignmentService(client, new AiResultCache());

        var outcome = await RunGatedAsync(client, service, descriptors, batchSize: 2, concurrency: 3, expectedConcurrent: 2);

        await Assert.That(client.MaxConcurrentCalls).IsGreaterThanOrEqualTo(2);
        await Assert.That(client.MaxConcurrentCalls).IsLessThanOrEqualTo(3);
        await Assert.That(outcome.IsComplete).IsTrue();
        await Assert.That(outcome.Assignments.Count).IsEqualTo(total);

        for (var index = 0; index < total; index++)
        {
            await Assert.That(outcome.Assignments[index]!.ElementId).IsEqualTo(descriptors[index].ElementId);
            await Assert.That(outcome.Assignments[index]!.Code).IsEqualTo(CodeFor(descriptors[index].ElementId));
        }
    }

    [Test]
    public async Task ConcurrencyAboveBatchCount_StartsEveryBatchAtOnce()
    {
        const int total = 6;
        var descriptors = Enumerable.Range(1, total).Select(id => Descriptor(id)).ToArray();
        var content = Assignments(descriptors.Select(descriptor => (descriptor.ElementId, WallsCode)).ToArray());
        var client = new FakeAiClient();
        for (var call = 0; call < 3; call++) client.EnqueueContent(content);
        var service = new AiAssignmentService(client, new AiResultCache());

        var outcome = await RunGatedAsync(client, service, descriptors, batchSize: 2, concurrency: 10, expectedConcurrent: 3);

        await Assert.That(client.MaxConcurrentCalls).IsEqualTo(3);
        await Assert.That(outcome.IsComplete).IsTrue();
        await Assert.That(outcome.Assignments.Count).IsEqualTo(total);
    }

    [Test]
    public async Task SequentialConcurrency_NeverOverlapsCalls()
    {
        foreach (var concurrency in new[] { 0, 1, -5 })
        {
            const int total = 6;
            var descriptors = Enumerable.Range(1, total).Select(id => Descriptor(id)).ToArray();
            var content = Assignments(descriptors.Select(descriptor => (descriptor.ElementId, WallsCode)).ToArray());
            var client = new FakeAiClient();
            for (var call = 0; call < 3; call++) client.EnqueueContent(content);
            var service = new AiAssignmentService(client, new AiResultCache());

            var outcome = await RunAsync(service, descriptors, batchSize: 2, concurrency);

            await Assert.That(client.MaxConcurrentCalls).IsEqualTo(1);
            await Assert.That(outcome.IsComplete).IsTrue();
        }
    }

    [Test]
    public async Task ParallelRun_ProgressIsMonotonicAndEndsAtTotal()
    {
        const int total = 12;
        var descriptors = Enumerable.Range(1, total).Select(id => Descriptor(id)).ToArray();
        var content = Assignments(descriptors.Select(descriptor => (descriptor.ElementId, WallsCode)).ToArray());
        var client = new FakeAiClient();
        for (var call = 0; call < 6; call++) client.EnqueueContent(content);
        var progress = new CollectingProgress();
        var service = new AiAssignmentService(client, new AiResultCache(), progress);

        var outcome = await RunAsync(service, descriptors, batchSize: 2, concurrency: 3);

        await Assert.That(outcome.IsComplete).IsTrue();
        await Assert.That(progress.Items.Count).IsEqualTo(6);

        for (var index = 0; index < progress.Items.Count; index++)
        {
            await Assert.That(progress.Items[index].BatchIndex).IsEqualTo(index + 1);
            await Assert.That(progress.Items[index].BatchCount).IsEqualTo(6);

            if (index > 0)
            {
                await Assert.That(progress.Items[index].ProcessedElements)
                    .IsGreaterThan(progress.Items[index - 1].ProcessedElements);
            }
        }

        await Assert.That(progress.Items[^1].ProcessedElements).IsEqualTo(total);
        await Assert.That(progress.Items[^1].BatchIndex).IsEqualTo(progress.Items[^1].BatchCount);
    }

    [Test]
    public async Task ClientError_PropagatesAndStopsFurtherBatches()
    {
        var client = new FakeAiClient().EnqueueError(new AiClientException("Провайдер недоступен"));
        var descriptors = Enumerable.Range(1, 3).Select(id => Descriptor(id)).ToArray();
        var service = new AiAssignmentService(client, new AiResultCache());

        await Assert.That(async () => await RunAsync(service, descriptors, batchSize: 1, concurrency: 1))
            .Throws<AiClientException>();

        await Assert.That(client.CallCount).IsEqualTo(1);
    }

    [Test]
    public async Task BrokenResponse_IsRetriedOnceAndThenSucceeds()
    {
        var client = new FakeAiClient()
            .EnqueueContent("Не могу назначить коды.")
            .EnqueueContent(Assignments((1, WallsCode)));
        var service = new AiAssignmentService(client, new AiResultCache());

        var outcome = await RunAsync(service, [Descriptor(1)], batchSize: 5, concurrency: 1);

        await Assert.That(client.CallCount).IsEqualTo(2);
        await Assert.That(outcome.IsComplete).IsTrue();
        await Assert.That(outcome.Assignments[0]!.Code).IsEqualTo(WallsCode);
    }

    [Test]
    public async Task BothResponsesBroken_YieldNullCodesAfterTwoCalls()
    {
        var client = new FakeAiClient()
            .EnqueueContent("Не могу назначить коды.")
            .EnqueueContent("Всё ещё не могу.");
        var service = new AiAssignmentService(client, new AiResultCache());

        var outcome = await RunAsync(
            service, [Descriptor(1), Descriptor(2)], batchSize: 5, concurrency: 1);

        await Assert.That(client.CallCount).IsEqualTo(2);
        await Assert.That(outcome.IsComplete).IsTrue();
        await Assert.That(outcome.Assignments.Count).IsEqualTo(2);
        await Assert.That(outcome.Assignments[0]!.Code).IsNull();
        await Assert.That(outcome.Assignments[1]!.Code).IsNull();
    }

    [Test]
    public async Task ElementMissingInResponse_GetsNullCodeWithoutRetry()
    {
        var cache = new AiResultCache();
        var client = new FakeAiClient().EnqueueContent(Assignments((1, WallsCode)));
        var service = new AiAssignmentService(client, cache);

        var outcome = await RunAsync(service, [Descriptor(1), Descriptor(2)], batchSize: 5, concurrency: 1);

        await Assert.That(client.CallCount).IsEqualTo(1);
        await Assert.That(outcome.Assignments[0]!.Code).IsEqualTo(WallsCode);
        await Assert.That(outcome.Assignments[1]!.Code).IsNull();
        await Assert.That(cache.Count).IsEqualTo(1);
    }

    [Test]
    public async Task StubCodeFromModel_IsAccepted()
    {
        var client = new FakeAiClient().EnqueueContent(Assignments((1, "999")));
        var service = new AiAssignmentService(client, new AiResultCache());

        var outcome = await RunAsync(service, [Descriptor(1)], batchSize: 5, concurrency: 1);

        await Assert.That(outcome.Assignments[0]!.Code).IsEqualTo("999");
    }

    [Test]
    public async Task ResultOrder_FollowsInputOrder()
    {
        ElementDescriptor[] descriptors = [Descriptor(1), Descriptor(2), Descriptor(3)];
        var client = new FakeAiClient().EnqueueContent(
            Assignments((3, DoorsCode), (2, WallsCode), (1, DoorsCode)));
        var service = new AiAssignmentService(client, new AiResultCache());

        var outcome = await RunAsync(service, descriptors, batchSize: 5, concurrency: 1);

        await Assert.That(outcome.Assignments[0]!.ElementId).IsEqualTo(1);
        await Assert.That(outcome.Assignments[1]!.ElementId).IsEqualTo(2);
        await Assert.That(outcome.Assignments[2]!.ElementId).IsEqualTo(3);
        await Assert.That(outcome.Assignments[0]!.Code).IsEqualTo(DoorsCode);
        await Assert.That(outcome.Assignments[1]!.Code).IsEqualTo(WallsCode);
    }

    private static Task<AiAssignmentOutcome> RunAsync(
        AiAssignmentService service,
        IReadOnlyList<ElementDescriptor> descriptors,
        int batchSize,
        int concurrency,
        CancellationToken cancellationToken = default)
    {
        return service.AssignAsync(
            descriptors, Positions, null, ContextVersion, Model, batchSize, concurrency, cancellationToken);
    }

    /// <summary>
    ///     Runs the assignment while a blocking client hook holds every call open until at least
    ///     <paramref name="expectedConcurrent" /> calls are in flight, then releases them.
    /// </summary>
    private static async Task<AiAssignmentOutcome> RunGatedAsync(
        FakeAiClient client,
        AiAssignmentService service,
        IReadOnlyList<ElementDescriptor> descriptors,
        int batchSize,
        int concurrency,
        int expectedConcurrent)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var barrierReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        client.BeforeResponse = (_, _) =>
        {
            if (client.ActiveCalls >= expectedConcurrent) barrierReached.TrySetResult();
            return release.Task;
        };

        var run = RunAsync(service, descriptors, batchSize, concurrency);

        try
        {
            await barrierReached.Task.WaitAsync(BarrierTimeout);
        }
        finally
        {
            release.TrySetResult();
        }

        return await run.WaitAsync(BarrierTimeout);
    }

    private static ElementDescriptor Descriptor(long elementId)
    {
        return new ElementDescriptor(
            elementId,
            $"type-{elementId}",
            "OST_Walls",
            "Стены",
            "Базовая стена",
            $"Стена {elementId}",
            typeElementId: 100);
    }

    private static string CodeFor(long elementId)
    {
        return elementId % 2 == 0 ? DoorsCode : WallsCode;
    }

    private static string Assignments(params (long ElementId, string Code)[] assignments)
    {
        var rows = assignments.Select(assignment =>
            $"{{\"elementId\": {assignment.ElementId}, \"code\": \"{assignment.Code}\"}}");

        return "[" + string.Join(", ", rows) + "]";
    }

    private static int CountElementRows(string content)
    {
        var lines = content.Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
        var begin = Array.IndexOf(lines, PromptBuilder.DataBegin);
        var end = Array.IndexOf(lines, PromptBuilder.DataEndMarker);

        if (begin < 0 || end <= begin) return 0;

        var rows = 0;

        for (var index = begin + 1; index < end; index++)
        {
            var line = lines[index];
            if (line.Length > 0 && char.IsDigit(line[0]) && line.Contains('|')) rows++;
        }

        return rows;
    }

    private sealed class CollectingProgress : IProgress<AiProgress>
    {
        public List<AiProgress> Items { get; } = new();

        public void Report(AiProgress value)
        {
            lock (Items) Items.Add(value);
        }
    }
}
