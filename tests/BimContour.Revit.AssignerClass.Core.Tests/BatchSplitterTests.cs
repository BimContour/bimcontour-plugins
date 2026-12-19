using BimContour.Revit.AssignerClass.Core.Ai;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class BatchSplitterTests
{
    [Test]
    public async Task ExactMultiple_ProducesEqualBatches()
    {
        var batches = BatchSplitter.Split([1, 2, 3, 4, 5, 6], 3);

        await Assert.That(batches.Count).IsEqualTo(2);
        await Assert.That(batches[0].Count).IsEqualTo(3);
        await Assert.That(batches[1].Count).IsEqualTo(3);
        await Assert.That(batches[0][0]).IsEqualTo(1);
        await Assert.That(batches[1][2]).IsEqualTo(6);
    }

    [Test]
    public async Task Remainder_GoesToLastBatch()
    {
        var batches = BatchSplitter.Split([1, 2, 3, 4, 5], 2);

        await Assert.That(batches.Count).IsEqualTo(3);
        await Assert.That(batches[0].Count).IsEqualTo(2);
        await Assert.That(batches[1].Count).IsEqualTo(2);
        await Assert.That(batches[2].Count).IsEqualTo(1);
        await Assert.That(batches[2][0]).IsEqualTo(5);
    }

    [Test]
    public async Task BatchLargerThanInput_ProducesSingleBatch()
    {
        var batches = BatchSplitter.Split([1, 2], 20);

        await Assert.That(batches.Count).IsEqualTo(1);
        await Assert.That(batches[0].Count).IsEqualTo(2);
    }

    [Test]
    public async Task EmptyInput_ProducesNoBatches()
    {
        var batches = BatchSplitter.Split(Array.Empty<int>(), 20);

        await Assert.That(batches.Count).IsEqualTo(0);
    }

    [Test]
    public async Task ZeroBatchSize_Throws()
    {
        await Assert.That(() => BatchSplitter.Split([1, 2, 3], 0))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task NegativeBatchSize_Throws()
    {
        await Assert.That(() => BatchSplitter.Split([1, 2, 3], -1))
            .Throws<ArgumentOutOfRangeException>();
    }
}
