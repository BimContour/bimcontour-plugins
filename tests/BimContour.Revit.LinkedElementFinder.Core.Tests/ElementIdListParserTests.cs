using BimContour.Revit.LinkedElementFinder.Core.Ids;

namespace BimContour.Revit.LinkedElementFinder.Core.Tests;

public sealed class ElementIdListParserTests
{
    [Test]
    public async Task SemicolonSeparatedIds_AreParsed()
    {
        var result = ElementIdListParser.Parse("100;200;300");

        await Assert.That(result.Ids).IsEquivalentTo(new long[] { 100, 200, 300 });
        await Assert.That(result.InvalidTokens).IsEmpty();
        await Assert.That(result.Truncated).IsFalse();
    }

    [Test]
    public async Task AllSupportedSeparators_AreAccepted()
    {
        // The id list is pasted from letters, reports and spreadsheets, so commas, semicolons, pipes
        // and any whitespace (space, tab, CR, LF) must split tokens.
        var result = ElementIdListParser.Parse("100,200|300 400\t500\r\n600;700");

        await Assert.That(result.Ids).IsEquivalentTo(new long[] { 100, 200, 300, 400, 500, 600, 700 });
        await Assert.That(result.InvalidTokens).IsEmpty();
    }

    [Test]
    public async Task SeparatorsOnly_ProduceEmptyResult()
    {
        var result = ElementIdListParser.Parse(" ; , | \t\r\n ");

        await Assert.That(result.HasIds).IsFalse();
        await Assert.That(result.InvalidTokens).IsEmpty();
        await Assert.That(result.Truncated).IsFalse();
    }

    [Test]
    public async Task Range_IsExpandedInclusive()
    {
        var result = ElementIdListParser.Parse("100-105");

        await Assert.That(result.Ids).IsEquivalentTo(new long[] { 100, 101, 102, 103, 104, 105 });
        await Assert.That(result.InvalidTokens).IsEmpty();
    }

    [Test]
    public async Task HashPrefix_IsIgnored_ForSinglesAndRanges()
    {
        // Ids copied from a report keep the «#» prefix; it must not turn the token into garbage.
        var result = ElementIdListParser.Parse("#100 #105-107 #110");

        await Assert.That(result.Ids).IsEquivalentTo(new long[] { 100, 105, 106, 107, 110 });
        await Assert.That(result.InvalidTokens).IsEmpty();
    }

    [Test]
    public async Task Duplicates_AreDropped_AndInputOrderIsKept()
    {
        // 5 is repeated and the range 4-6 overlaps it: the result is the first occurrence order.
        var ids = ElementIdListParser.Parse("5 3 4-6 5").Ids;

        await Assert.That(ids.Count).IsEqualTo(4);
        await Assert.That(ids[0]).IsEqualTo(5L);
        await Assert.That(ids[1]).IsEqualTo(3L);
        await Assert.That(ids[2]).IsEqualTo(4L);
        await Assert.That(ids[3]).IsEqualTo(6L);
    }

    [Test]
    public async Task InvalidTokens_AreCollectedInInputOrder()
    {
        var result = ElementIdListParser.Parse("abc 10 12.5 20 x-y");

        await Assert.That(result.Ids).IsEquivalentTo(new long[] { 10, 20 });
        await Assert.That(result.InvalidTokens).IsEquivalentTo(new[] { "abc", "12.5", "x-y" });
    }

    [Test]
    public async Task ZeroAndNegativeIds_AreInvalid()
    {
        // Revit element ids are positive; zero and negatives (R22/R23 store a truncated int32) must
        // not reach the search service.
        var result = ElementIdListParser.Parse("0 -5 -100");

        await Assert.That(result.Ids).IsEmpty();
        await Assert.That(result.InvalidTokens).IsEquivalentTo(new[] { "0", "-5", "-100" });
    }

    [Test]
    public async Task ZeroRange_IsInvalid()
    {
        var result = ElementIdListParser.Parse("0-3");

        await Assert.That(result.Ids).IsEmpty();
        await Assert.That(result.InvalidTokens).IsEquivalentTo(new[] { "0-3" });
    }

    [Test]
    public async Task ReversedRange_IsInvalid()
    {
        var result = ElementIdListParser.Parse("10-5");

        await Assert.That(result.Ids).IsEmpty();
        await Assert.That(result.InvalidTokens).IsEquivalentTo(new[] { "10-5" });
    }

    [Test]
    public async Task Large64BitIds_AreParsed()
    {
        // R24+ element ids are 64-bit and routinely exceed int32.MaxValue.
        var result = ElementIdListParser.Parse("1234567890123");

        await Assert.That(result.Ids).IsEquivalentTo(new[] { 1234567890123L });
        await Assert.That(result.Truncated).IsFalse();
    }

    [Test]
    public async Task MaxCount_KeepsFirstIds_AndSetsTruncated()
    {
        var result = ElementIdListParser.Parse("10 20 30 40", maxCount: 3);

        await Assert.That(result.Ids).IsEquivalentTo(new long[] { 10, 20, 30 });
        await Assert.That(result.Truncated).IsTrue();
    }

    [Test]
    public async Task Range_StopsAtMaxCount()
    {
        var result = ElementIdListParser.Parse("1-10", maxCount: 4);

        await Assert.That(result.Ids).IsEquivalentTo(new long[] { 1, 2, 3, 4 });
        await Assert.That(result.Truncated).IsTrue();
    }

    [Test]
    public async Task ExactMaxCount_IsNotTruncated()
    {
        var result = ElementIdListParser.Parse("1 2 3", maxCount: 3);

        await Assert.That(result.Ids).IsEquivalentTo(new long[] { 1, 2, 3 });
        await Assert.That(result.Truncated).IsFalse();
    }

    [Test]
    public async Task Duplicates_DoNotConsumeTheMaxCountBudget()
    {
        // Four tokens, one unique id: the cap counts ids, not tokens, so nothing is truncated.
        var result = ElementIdListParser.Parse("1 1 1 1", maxCount: 1);

        await Assert.That(result.Ids).IsEquivalentTo(new long[] { 1 });
        await Assert.That(result.Truncated).IsFalse();
    }

    [Test]
    public async Task NullOrWhitespaceText_ParsesToEmptyResult()
    {
        foreach (var text in new[] { null, string.Empty, "   \t\r\n " })
        {
            var result = ElementIdListParser.Parse(text);

            await Assert.That(result.HasIds).IsFalse();
            await Assert.That(result.InvalidTokens).IsEmpty();
            await Assert.That(result.Truncated).IsFalse();
        }
    }

    [Test]
    public async Task NonPositiveMaxCount_Throws()
    {
        await Assert.That(() => ElementIdListParser.Parse("1", 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ElementIdListParser.Parse("1", -5)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task HasIds_ReflectsTheParsedIds()
    {
        await Assert.That(ElementIdListParser.Parse("1").HasIds).IsTrue();
        await Assert.That(ElementIdListParser.Parse("abc").HasIds).IsFalse();
    }
}
