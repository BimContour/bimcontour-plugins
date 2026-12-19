using BimContour.Revit.ElementVolume.Core.Materials;

namespace BimContour.Revit.ElementVolume.Core.Tests;

public sealed class MaterialNameFilterTests
{
    [Test]
    public async Task Parse_SplitsOnSemicolons()
    {
        var filter = MaterialNameFilter.Parse("Керамогранит; Штукатурка; Краска");

        await Assert.That(filter.Patterns.Count).IsEqualTo(3);
        await Assert.That(filter.Patterns[0]).IsEqualTo("Керамогранит");
        await Assert.That(filter.Patterns[2]).IsEqualTo("Краска");
    }

    [Test]
    public async Task Parse_SplitsOnCommasAndMixedSeparators()
    {
        var filter = MaterialNameFilter.Parse("Керамогранит,Плитка; Штукатурка, Краска");

        await Assert.That(filter.Patterns).IsEquivalentTo(["Керамогранит", "Плитка", "Штукатурка", "Краска"]);
    }

    [Test]
    public async Task Parse_TrimsEntriesAndDropsEmptyOnes()
    {
        var filter = MaterialNameFilter.Parse("  Керамогранит ;; , Отделка ,, ");

        await Assert.That(filter.Patterns).IsEquivalentTo(["Керамогранит", "Отделка"]);
        await Assert.That(filter.IsEmpty).IsFalse();
    }

    [Test]
    public async Task Parse_NullOrWhitespace_IsEmpty()
    {
        await Assert.That(MaterialNameFilter.Parse(null).IsEmpty).IsTrue();
        await Assert.That(MaterialNameFilter.Parse(string.Empty).IsEmpty).IsTrue();
        await Assert.That(MaterialNameFilter.Parse("  ; , ").IsEmpty).IsTrue();
    }

    [Test]
    public async Task Parse_DuplicatePatterns_AreKeptOnceIgnoringCase()
    {
        var filter = MaterialNameFilter.Parse("Плитка; плитка; ПЛИТКА");

        await Assert.That(filter.Patterns.Count).IsEqualTo(1);
        await Assert.That(filter.Patterns[0]).IsEqualTo("Плитка");
    }

    [Test]
    public async Task IsExcluded_MatchesSubstringIgnoringCase()
    {
        var filter = MaterialNameFilter.Parse("Керамогранит; Штукатурка");

        await Assert.That(filter.IsExcluded("_06_Керамогранит_Серый светлый_600х600мм")).IsTrue();
        await Assert.That(filter.IsExcluded("керамогранит")).IsTrue();
        await Assert.That(filter.IsExcluded("КЕРАМОГРАНИТ")).IsTrue();
        await Assert.That(filter.IsExcluded("_01_Бетон")).IsFalse();
    }

    [Test]
    public async Task IsExcluded_EmptyFilter_ExcludesNothing()
    {
        var filter = MaterialNameFilter.Parse(null);

        await Assert.That(filter.IsExcluded("Керамогранит")).IsFalse();
        await Assert.That(filter.IsExcluded(null)).IsFalse();
    }

    [Test]
    public async Task IsExcluded_MissingName_IsNotExcluded()
    {
        var filter = MaterialNameFilter.Parse("Керамогранит");

        await Assert.That(filter.IsExcluded(null)).IsFalse();
        await Assert.That(filter.IsExcluded(string.Empty)).IsFalse();
        await Assert.That(filter.IsExcluded("   ")).IsFalse();
    }
}
