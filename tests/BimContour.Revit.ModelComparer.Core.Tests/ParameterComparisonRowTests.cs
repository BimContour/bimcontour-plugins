using BimContour.Revit.ModelComparer.Core.Comparison;
using BimContour.Revit.ModelComparer.Core.Parameters;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     The «Параметры» row model: a matched pair keeps both sides, a one-sided row keeps only its
///     element and shows the pair's new side (or the only side of the element) as the display element.
/// </summary>
public sealed class ParameterComparisonRowTests
{
    private static readonly ParameterComparisonValue[] NoValues = Array.Empty<ParameterComparisonValue>();

    [Test]
    public async Task MatchedPairRow_ExposesBothSides()
    {
        var pair = TestData.Pair(1, 11, "uid-pair", "12.03", "12.03");
        var row = new ParameterComparisonRow(pair, new[] { new ParameterComparisonValue("P1", "old", "new") });

        await Assert.That(row.IsMatchedPair).IsTrue();
        await Assert.That(row.IsOnlyInOriginal).IsFalse();
        await Assert.That(row.IsOnlyInModified).IsFalse();
        await Assert.That(row.Pair).IsSameReferenceAs(pair);
        await Assert.That(row.OneSided).IsNull();
        await Assert.That(row.DisplayElement).IsSameReferenceAs(pair.Modified);
        await Assert.That(row.OriginalElementId).IsEqualTo(1);
        await Assert.That(row.ModifiedElementId).IsEqualTo(11);
        await Assert.That(row.HasChanges).IsTrue();
        await Assert.That(row.ChangedCount).IsEqualTo(1);
    }

    [Test]
    public async Task OriginalOnlyRow_ShowsTheOldSide()
    {
        var original = TestData.Snapshot(2, "uid-removed");
        var reported = new ComparisonRow(ComparisonRowKind.OnlyInOriginal, original, null);
        var row = new ParameterComparisonRow(reported, NoValues);

        await Assert.That(row.IsMatchedPair).IsFalse();
        await Assert.That(row.IsOnlyInOriginal).IsTrue();
        await Assert.That(row.IsOnlyInModified).IsFalse();
        await Assert.That(row.Pair).IsNull();
        await Assert.That(row.OneSided).IsSameReferenceAs(reported);
        await Assert.That(row.DisplayElement).IsSameReferenceAs(original);
        await Assert.That(row.OriginalElementId).IsEqualTo(2);
        await Assert.That(row.ModifiedElementId).IsEqualTo(0);
        await Assert.That(row.HasChanges).IsFalse();
    }

    [Test]
    public async Task ModifiedOnlyRow_ShowsTheNewSide()
    {
        var modified = TestData.Snapshot(22, "uid-added");
        var reported = new ComparisonRow(ComparisonRowKind.OnlyInModified, null, modified);
        var row = new ParameterComparisonRow(reported, NoValues);

        await Assert.That(row.IsMatchedPair).IsFalse();
        await Assert.That(row.IsOnlyInModified).IsTrue();
        await Assert.That(row.IsOnlyInOriginal).IsFalse();
        await Assert.That(row.OneSided).IsSameReferenceAs(reported);
        await Assert.That(row.DisplayElement).IsSameReferenceAs(modified);
        await Assert.That(row.OriginalElementId).IsEqualTo(0);
        await Assert.That(row.ModifiedElementId).IsEqualTo(22);
    }

    [Test]
    public async Task MatchedPairRow_NullPair_ThrowsArgumentNullException()
    {
        await Assert.That(() => new ParameterComparisonRow((MatchedElementPair)null!, NoValues))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Rows_NullValues_ThrowArgumentNullException()
    {
        var pair = TestData.Pair(1, 11, "uid-pair", "12.03", "12.03");
        var reported = new ComparisonRow(
            ComparisonRowKind.OnlyInOriginal,
            TestData.Snapshot(2, "uid-removed"),
            null);

        await Assert.That(() => new ParameterComparisonRow(pair, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => new ParameterComparisonRow(reported, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task OneSidedRow_NullRow_ThrowsArgumentNullException()
    {
        await Assert.That(() => new ParameterComparisonRow((ComparisonRow)null!, NoValues))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task OneSidedRow_WithBothSides_ThrowsArgumentException()
    {
        var paired = new ComparisonRow(
            ComparisonRowKind.CodeChanged,
            TestData.Snapshot(1, "uid", "12.03"),
            TestData.Snapshot(11, "uid", "12.04"));

        await Assert.That(() => new ParameterComparisonRow(paired, NoValues)).Throws<ArgumentException>();
    }
}
