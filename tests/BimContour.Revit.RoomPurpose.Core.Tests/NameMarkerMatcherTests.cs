using BimContour.Revit.RoomPurpose.Core.Rules;

namespace BimContour.Revit.RoomPurpose.Core.Tests;

public sealed class NameMarkerMatcherTests
{
    [Test]
    public async Task Marker_MatchesAnywhereInName()
    {
        await Assert.That(NameMarkerMatcher.Matches("С/У", "С/У")).IsTrue();
        await Assert.That(NameMarkerMatcher.Matches("С/У 1", "С/У")).IsTrue();
        await Assert.That(NameMarkerMatcher.Matches("Кабинка С/У-2", "С/У")).IsTrue();
    }

    [Test]
    public async Task Marker_IsCaseInsensitive()
    {
        await Assert.That(NameMarkerMatcher.Matches("с/у", "С/У")).IsTrue();
        await Assert.That(NameMarkerMatcher.Matches("СТЕКЛО 10 мм", "стекло")).IsTrue();
        await Assert.That(NameMarkerMatcher.Matches("Дверь стеклянная", "Стеклянная")).IsTrue();
    }

    [Test]
    public async Task SeveralMarkers_MatchAnyOfThem()
    {
        await Assert.That(NameMarkerMatcher.Matches("Дверь стеклянная", "стекло; Стеклянная")).IsTrue();
        await Assert.That(NameMarkerMatcher.Matches("Дверь стекло 600", "стекло; Стеклянная")).IsTrue();
        await Assert.That(NameMarkerMatcher.Matches("Дверь металлическая", "стекло; Стеклянная")).IsFalse();
    }

    [Test]
    public async Task Markers_AreTrimmedBeforeComparison()
    {
        await Assert.That(NameMarkerMatcher.Matches("С/У 1", "  С/У  ")).IsTrue();
        await Assert.That(NameMarkerMatcher.Matches("Дверь стеклянная", "стекло ;  Стеклянная")).IsTrue();
    }

    [Test]
    public async Task NamesWithoutMarker_DoNotMatch()
    {
        await Assert.That(NameMarkerMatcher.Matches("Санузел", "С/У")).IsFalse();
        await Assert.That(NameMarkerMatcher.Matches("Коридор", "С/У")).IsFalse();
        await Assert.That(NameMarkerMatcher.Matches(null, "С/У")).IsFalse();
        await Assert.That(NameMarkerMatcher.Matches(string.Empty, "С/У")).IsFalse();
        await Assert.That(NameMarkerMatcher.Matches("   ", "С/У")).IsFalse();
    }

    [Test]
    public async Task EmptyMarkerList_MatchesNothing()
    {
        await Assert.That(NameMarkerMatcher.Matches("С/У 1", null)).IsFalse();
        await Assert.That(NameMarkerMatcher.Matches("С/У 1", string.Empty)).IsFalse();
        await Assert.That(NameMarkerMatcher.Matches("С/У 1", "   ")).IsFalse();
        await Assert.That(NameMarkerMatcher.Matches("С/У 1", " ; ")).IsFalse();
    }

    [Test]
    public async Task DefaultMarkers_MatchBuiltInConditions()
    {
        await Assert.That(NameMarkerMatcher.Matches("Дверь стеклянная", PurposeRuleSet.DefaultGlassNameMarker)).IsTrue();
        await Assert.That(NameMarkerMatcher.Matches("Дверь стекло 600", PurposeRuleSet.DefaultGlassNameMarker)).IsTrue();
        await Assert.That(NameMarkerMatcher.Matches("Кабинка С/У 2", PurposeRuleSet.DefaultSanitaryNameMarker)).IsTrue();
    }
}
