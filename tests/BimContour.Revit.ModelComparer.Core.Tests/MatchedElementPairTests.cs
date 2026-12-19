using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     The matched pair of the same element in both model versions: both snapshots, the ids, the codes
///     and the code-matched flag the parameters tab selects the pairs by.
/// </summary>
public sealed class MatchedElementPairTests
{
    [Test]
    public async Task Constructor_ExposesBothSidesAndTheirFields()
    {
        var original = TestData.Snapshot(10, "uid-a", code: "12.03");
        var modified = TestData.Snapshot(20, "uid-a", code: "12.03");

        var pair = new MatchedElementPair(original, modified);

        await Assert.That(pair.Original).IsSameReferenceAs(original);
        await Assert.That(pair.Modified).IsSameReferenceAs(modified);
        await Assert.That(pair.UniqueId).IsEqualTo("uid-a");
        await Assert.That(pair.OriginalElementId).IsEqualTo(10L);
        await Assert.That(pair.ModifiedElementId).IsEqualTo(20L);
        await Assert.That(pair.OriginalCode).IsEqualTo("12.03");
        await Assert.That(pair.ModifiedCode).IsEqualTo("12.03");
        await Assert.That(pair.Code).IsEqualTo("12.03");
    }

    [Test]
    public async Task Code_IsTheNewModelsCode()
    {
        var pair = TestData.Pair(10, 20, "uid-a", "old", "new");

        await Assert.That(pair.Code).IsEqualTo("new");
    }

    [Test]
    public async Task CodeMatched_WhenBothCodesAreFilledAndEqualIgnoringCase()
    {
        var pair = TestData.Pair(10, 20, "uid-a", "AbC-12.03", "aBc-12.03");

        await Assert.That(pair.CodeMatched).IsTrue();
    }

    [Test]
    public async Task CodeMatched_WhenBothCodesAreEmpty_IsFalse()
    {
        var pair = TestData.Pair(10, 20, "uid-a");

        await Assert.That(pair.CodeMatched).IsFalse();
    }

    [Test]
    public async Task CodeMatched_WhenOneCodeIsEmpty_IsFalse()
    {
        var added = TestData.Pair(10, 20, "uid-a", originalCode: null, modifiedCode: "12.03");
        var lost = TestData.Pair(10, 20, "uid-b", originalCode: "12.03", modifiedCode: null);

        await Assert.That(added.CodeMatched).IsFalse();
        await Assert.That(lost.CodeMatched).IsFalse();
    }

    [Test]
    public async Task CodeMatched_WhenTheCodesDiffer_IsFalse()
    {
        var pair = TestData.Pair(10, 20, "uid-a", "12.03", "12.04");

        await Assert.That(pair.CodeMatched).IsFalse();
    }

    [Test]
    public async Task Constructor_WithNullOriginal_ThrowsArgumentNullException()
    {
        await Assert.That(() => new MatchedElementPair(null!, TestData.Snapshot(1, "uid-a")))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Constructor_WithNullModified_ThrowsArgumentNullException()
    {
        await Assert.That(() => new MatchedElementPair(TestData.Snapshot(1, "uid-a"), null!))
            .Throws<ArgumentNullException>();
    }
}
