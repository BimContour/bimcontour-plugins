using BimContour.Revit.ElementLength.Core.Sections;

namespace BimContour.Revit.ElementLength.Core.Tests;

public sealed class SectionGroupKeyTests
{
    [Test]
    public async Task StripWidths1270_1275_1280_ShareOneKey()
    {
        // The «195» strip from the reference model, modelled in three width variations.
        var a = new SectionGroupKey(195, 6, 1270.0);
        var b = new SectionGroupKey(195, 6, 1275.0);
        var c = new SectionGroupKey(195, 6, 1280.0);

        await Assert.That(a).IsEqualTo(b);
        await Assert.That(a).IsEqualTo(c);
        await Assert.That(b).IsEqualTo(c);
    }

    [Test]
    public async Task Areas270And305_AreDifferentKeys()
    {
        // L40x4 from the reference model: two real thicknesses (270 vs 305 mm²).
        var thin = new SectionGroupKey(40, 40, 270.0);
        var thick = new SectionGroupKey(40, 40, 305.0);

        await Assert.That(thin).IsNotEqualTo(thick);
    }

    [Test]
    public async Task Areas6145And6070_ShareOneKey()
    {
        // I35B2 from the reference model, modelled with slightly different section areas.
        var a = new SectionGroupKey(350, 155, 6145.0);
        var b = new SectionGroupKey(350, 155, 6070.0);

        await Assert.That(a).IsEqualTo(b);
    }

    [Test]
    public async Task Areas6144And9380_AreDifferentKeys()
    {
        // SHS200x8 and SHS200x12.5: far apart in area, the grid must not flatten them into one
        // bucket — they carry different masses per running meter.
        var thin = new SectionGroupKey(200, 200, 6144.0);
        var thick = new SectionGroupKey(200, 200, 9380.0);

        await Assert.That(thin).IsNotEqualTo(thick);
    }

    [Test]
    public async Task GridBoundary_HasNoJump()
    {
        // The fixed 20 mm² step and the geometric grid meet at index 25 without a gap or a
        // double-count: 490 (below) and 500 (above) land in the same bucket.
        var below = new SectionGroupKey(200, 200, 490.0);
        var above = new SectionGroupKey(200, 200, 500.0);

        await Assert.That(below.AreaBucketIndex).IsEqualTo(25);
        await Assert.That(above.AreaBucketIndex).IsEqualTo(25);
        await Assert.That(below).IsEqualTo(above);
    }

    [Test]
    public async Task AreaBucketIndex_NeverDecreasesAsAreaGrows()
    {
        var previous = new SectionGroupKey(200, 200, 1.0).AreaBucketIndex;
        foreach (var area in new[] { 20.0, 100.0, 490.0, 500.0, 520.0, 1000.0, 2500.0, 6144.0, 9380.0, 20000.0 })
        {
            var current = new SectionGroupKey(200, 200, area).AreaBucketIndex;
            await Assert.That(current).IsGreaterThanOrEqualTo(previous);
            previous = current;
        }
    }

    [Test]
    public async Task WidthsRoundedToWholeMillimeter_ShareOneKey()
    {
        var a = new SectionGroupKey(199.6, 100.0, 500.0);
        var b = new SectionGroupKey(200.4, 100.0, 500.0);

        await Assert.That(a).IsEqualTo(b);
        await Assert.That(a.WidthMm).IsEqualTo(200);
    }

    [Test]
    public async Task DifferentWidths_AreDifferentKeys()
    {
        await Assert.That(new SectionGroupKey(200, 200, 7600.0)).IsNotEqualTo(new SectionGroupKey(300, 200, 7600.0));
    }

    [Test]
    public async Task EqualKeys_HaveEqualHashCodes()
    {
        var a = new SectionGroupKey(195, 6, 1270.0);
        var b = new SectionGroupKey(195, 6, 1275.0);

        await Assert.That(a.GetHashCode()).IsEqualTo(b.GetHashCode());
    }

    [Test]
    public async Task ToString_ParsesBackToTheSameKey()
    {
        var key = new SectionGroupKey(200, 200, 7600.0);

        var parsed = SectionGroupKey.TryParse(key.ToString(), out var roundTripped);

        await Assert.That(parsed).IsTrue();
        await Assert.That(roundTripped).IsEqualTo(key);
    }

    [Test]
    public async Task TryParse_RejectsMalformedText()
    {
        await Assert.That(SectionGroupKey.TryParse(null, out _)).IsFalse();
        await Assert.That(SectionGroupKey.TryParse(string.Empty, out _)).IsFalse();
        await Assert.That(SectionGroupKey.TryParse("200x200", out _)).IsFalse();
        await Assert.That(SectionGroupKey.TryParse("axb#1", out _)).IsFalse();
    }
}
