using BimContour.Revit.LinkedElementFinder.Core.Ids;

namespace BimContour.Revit.LinkedElementFinder.Core.Tests;

public sealed class ElementIdListParserRangeOverflowTests
{
    [Test]
    public async Task RangeEndingAtLongMaxValue_DoesNotWrapIntoNegativeIds()
    {
        // The range loop used to increment past long.MaxValue, wrap to long.MinValue and keep adding
        // garbage until the cap fired. The range must stop exactly at its last value.
        var first = long.MaxValue - 2;
        var result = ElementIdListParser.Parse($"{first}-{long.MaxValue}");

        await Assert.That(result.Ids).IsEquivalentTo(new[] { first, long.MaxValue - 1, long.MaxValue });
        await Assert.That(result.InvalidTokens).IsEmpty();
        await Assert.That(result.Truncated).IsFalse();
        await Assert.That(result.Ids.All(id => id > 0)).IsTrue();
    }

    [Test]
    public async Task RangeOverflow_IsCappedByMaxCountWithoutNegativeIds()
    {
        var first = long.MaxValue - 10;
        var result = ElementIdListParser.Parse($"{first}-{long.MaxValue}", maxCount: 4);

        await Assert.That(result.Ids.Count).IsEqualTo(4);
        await Assert.That(result.Truncated).IsTrue();
        await Assert.That(result.Ids.All(id => id > 0)).IsTrue();
    }
}
