using BimContour.Revit.ModelComparer.Core.Comparison;
using BimContour.Revit.ModelComparer.Core.Parameters;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     The room area totals of the matched pairs: the sums of both model versions in square meters,
///     their difference, the room counters and the missing-area behaviour.
/// </summary>
public sealed class AreaTotalsTests
{
    private const double Epsilon = 1e-9;

    [Test]
    public async Task Sum_AddsBothSidesAndSubtractsTheDifference()
    {
        var pairs = new[]
        {
            TestData.Pair(10, 20, "uid-a", originalIsRoom: true, modifiedIsRoom: true),
            TestData.Pair(11, 21, "uid-b", originalIsRoom: true, modifiedIsRoom: true)
        };
        var originalAreas = new Dictionary<long, double> { [10] = 10.5, [11] = 20.0 };
        var modifiedAreas = new Dictionary<long, double> { [20] = 12.0, [21] = 19.5 };

        var totals = AreaTotals.Sum(pairs, originalAreas, modifiedAreas);

        await Assert.That(totals.RoomCount).IsEqualTo(2);
        await Assert.That(totals.OriginalRoomCount).IsEqualTo(2);
        await Assert.That(totals.ModifiedRoomCount).IsEqualTo(2);
        await AssertClose(totals.OriginalSquareMeters, 30.5);
        await AssertClose(totals.ModifiedSquareMeters, 31.5);
        await AssertClose(totals.DifferenceSquareMeters, 1.0);
        await Assert.That(totals.HasValues).IsTrue();
    }

    [Test]
    public async Task Sum_ShrunkRooms_GiveANegativeDifference()
    {
        var pairs = new[]
        {
            TestData.Pair(10, 20, "uid-a", originalIsRoom: true, modifiedIsRoom: true),
            TestData.Pair(11, 21, "uid-b", originalIsRoom: true, modifiedIsRoom: true)
        };
        var originalAreas = new Dictionary<long, double> { [10] = 20.0, [11] = 30.0 };
        var modifiedAreas = new Dictionary<long, double> { [20] = 18.0, [21] = 27.5 };

        var totals = AreaTotals.Sum(pairs, originalAreas, modifiedAreas);

        await AssertClose(totals.OriginalSquareMeters, 50.0);
        await AssertClose(totals.ModifiedSquareMeters, 45.5);
        await AssertClose(totals.DifferenceSquareMeters, -4.5);
    }

    [Test]
    public async Task Sum_MissingAreaContributesZeroAndIsNotCounted()
    {
        var pairs = new[] { TestData.Pair(10, 20, "uid-a", originalIsRoom: true, modifiedIsRoom: true) };
        var originalAreas = new Dictionary<long, double> { [10] = 10.0 };
        var modifiedAreas = new Dictionary<long, double>();

        var totals = AreaTotals.Sum(pairs, originalAreas, modifiedAreas);

        await Assert.That(totals.RoomCount).IsEqualTo(1);
        await Assert.That(totals.OriginalRoomCount).IsEqualTo(1);
        await Assert.That(totals.ModifiedRoomCount).IsEqualTo(0);
        await AssertClose(totals.OriginalSquareMeters, 10.0);
        await AssertClose(totals.ModifiedSquareMeters, 0.0);
        await AssertClose(totals.DifferenceSquareMeters, -10.0);
        await Assert.That(totals.HasValues).IsTrue();
    }

    [Test]
    public async Task Sum_OnlyTheNewModelArea_IsAPositiveDifference()
    {
        var pairs = new[] { TestData.Pair(10, 20, "uid-a", originalIsRoom: true, modifiedIsRoom: true) };
        var originalAreas = new Dictionary<long, double>();
        var modifiedAreas = new Dictionary<long, double> { [20] = 5.0 };

        var totals = AreaTotals.Sum(pairs, originalAreas, modifiedAreas);

        await Assert.That(totals.OriginalRoomCount).IsEqualTo(0);
        await Assert.That(totals.ModifiedRoomCount).IsEqualTo(1);
        await AssertClose(totals.DifferenceSquareMeters, 5.0);
        await Assert.That(totals.HasValues).IsTrue();
    }

    [Test]
    public async Task Sum_NonRoomPairs_AreIgnored()
    {
        var pairs = new[] { TestData.Pair(10, 20, "uid-a") };
        var originalAreas = new Dictionary<long, double> { [10] = 100.0 };
        var modifiedAreas = new Dictionary<long, double> { [20] = 200.0 };

        var totals = AreaTotals.Sum(pairs, originalAreas, modifiedAreas);

        await Assert.That(totals.RoomCount).IsEqualTo(0);
        await Assert.That(totals.OriginalRoomCount).IsEqualTo(0);
        await Assert.That(totals.ModifiedRoomCount).IsEqualTo(0);
        await AssertClose(totals.OriginalSquareMeters, 0.0);
        await AssertClose(totals.ModifiedSquareMeters, 0.0);
        await AssertClose(totals.DifferenceSquareMeters, 0.0);
        await Assert.That(totals.HasValues).IsFalse();
    }

    [Test]
    public async Task Sum_PairWithOnlyTheNewSideARoom_IsCounted()
    {
        var pairs = new[] { TestData.Pair(10, 20, "uid-a", modifiedIsRoom: true) };
        var modifiedAreas = new Dictionary<long, double> { [20] = 7.0 };

        var totals = AreaTotals.Sum(pairs, new Dictionary<long, double>(), modifiedAreas);

        await Assert.That(totals.RoomCount).IsEqualTo(1);
        await Assert.That(totals.OriginalRoomCount).IsEqualTo(0);
        await Assert.That(totals.ModifiedRoomCount).IsEqualTo(1);
        await AssertClose(totals.DifferenceSquareMeters, 7.0);
    }

    [Test]
    public async Task Sum_PairWithOnlyTheOldSideARoom_IsCounted()
    {
        var pairs = new[] { TestData.Pair(10, 20, "uid-a", originalIsRoom: true) };
        var originalAreas = new Dictionary<long, double> { [10] = 3.5 };

        var totals = AreaTotals.Sum(pairs, originalAreas, new Dictionary<long, double>());

        await Assert.That(totals.RoomCount).IsEqualTo(1);
        await Assert.That(totals.OriginalRoomCount).IsEqualTo(1);
        await Assert.That(totals.ModifiedRoomCount).IsEqualTo(0);
        await AssertClose(totals.DifferenceSquareMeters, -3.5);
    }

    [Test]
    public async Task Sum_LooksEachAreaUpByIdOfItsOwnSide()
    {
        var pairs = new[] { TestData.Pair(10, 20, "uid-a", originalIsRoom: true, modifiedIsRoom: true) };
        var originalAreas = new Dictionary<long, double> { [20] = 99.0 };
        var modifiedAreas = new Dictionary<long, double> { [10] = 77.0 };

        var totals = AreaTotals.Sum(pairs, originalAreas, modifiedAreas);

        await Assert.That(totals.OriginalRoomCount).IsEqualTo(0);
        await Assert.That(totals.ModifiedRoomCount).IsEqualTo(0);
        await Assert.That(totals.HasValues).IsFalse();
    }

    [Test]
    public async Task Sum_RoomPairWithoutAreas_IsCountedWithNoValues()
    {
        var pairs = new[] { TestData.Pair(10, 20, "uid-a", originalIsRoom: true, modifiedIsRoom: true) };

        var totals = AreaTotals.Sum(
            pairs,
            new Dictionary<long, double>(),
            new Dictionary<long, double>());

        await Assert.That(totals.RoomCount).IsEqualTo(1);
        await Assert.That(totals.HasValues).IsFalse();
        await AssertClose(totals.DifferenceSquareMeters, 0.0);
    }

    [Test]
    public async Task Sum_ZeroAreaRead_CountsAsAValue()
    {
        var pairs = new[] { TestData.Pair(10, 20, "uid-a", originalIsRoom: true, modifiedIsRoom: true) };
        var areas = new Dictionary<long, double> { [10] = 0.0, [20] = 0.0 };

        var totals = AreaTotals.Sum(pairs, areas, areas);

        await Assert.That(totals.OriginalRoomCount).IsEqualTo(1);
        await Assert.That(totals.ModifiedRoomCount).IsEqualTo(1);
        await Assert.That(totals.HasValues).IsTrue();
    }

    [Test]
    public async Task Sum_EmptyPairs_IsEmpty()
    {
        var totals = AreaTotals.Sum(
            Array.Empty<MatchedElementPair>(),
            new Dictionary<long, double>(),
            new Dictionary<long, double>());

        await Assert.That(totals.RoomCount).IsEqualTo(0);
        await Assert.That(totals.OriginalRoomCount).IsEqualTo(0);
        await Assert.That(totals.ModifiedRoomCount).IsEqualTo(0);
        await AssertClose(totals.OriginalSquareMeters, 0.0);
        await AssertClose(totals.ModifiedSquareMeters, 0.0);
        await AssertClose(totals.DifferenceSquareMeters, 0.0);
        await Assert.That(totals.HasValues).IsFalse();
    }

    [Test]
    public async Task Sum_WithNullPairs_ThrowsArgumentNullException()
    {
        await Assert.That(() => AreaTotals.Sum(
                null!,
                new Dictionary<long, double>(),
                new Dictionary<long, double>()))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Sum_WithNullOriginalAreas_ThrowsArgumentNullException()
    {
        await Assert.That(() => AreaTotals.Sum(
                Array.Empty<MatchedElementPair>(),
                null!,
                new Dictionary<long, double>()))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Sum_WithNullModifiedAreas_ThrowsArgumentNullException()
    {
        await Assert.That(() => AreaTotals.Sum(
                Array.Empty<MatchedElementPair>(),
                new Dictionary<long, double>(),
                null!))
            .Throws<ArgumentNullException>();
    }

    private static async Task AssertClose(double actual, double expected) =>
        await Assert.That(Math.Abs(actual - expected)).IsLessThan(Epsilon);
}
