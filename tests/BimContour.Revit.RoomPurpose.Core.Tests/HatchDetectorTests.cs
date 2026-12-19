using BimContour.Revit.RoomPurpose.Core.Rules;

namespace BimContour.Revit.RoomPurpose.Core.Tests;

public sealed class HatchDetectorTests
{
    [Test]
    public async Task FamilyNameMarker_MarksHatch()
    {
        await Assert.That(HatchDetector.IsHatchName("Люк противопожарный", "600x600")).IsTrue();
    }

    [Test]
    public async Task TypeNameMarker_MarksHatch()
    {
        await Assert.That(HatchDetector.IsHatchName("Пользовательский", "Лючок 300x300")).IsTrue();
    }

    [Test]
    public async Task Marker_IsCaseInsensitive()
    {
        await Assert.That(HatchDetector.IsHatchName("ЛЮК", null)).IsTrue();
        await Assert.That(HatchDetector.IsHatchName(null, "Лючок")).IsTrue();
        await Assert.That(HatchDetector.IsHatchName("лЮк", null)).IsTrue();
        await Assert.That(HatchDetector.IsHatchName(null, "лЮчОк")).IsTrue();
    }

    [Test]
    public async Task Marker_MatchesCaseForms()
    {
        await Assert.That(HatchDetector.IsHatchName("Люки", null)).IsTrue();
        await Assert.That(HatchDetector.IsHatchName("Дверь люка", null)).IsTrue();
        await Assert.That(HatchDetector.IsHatchName(null, "Лючками")).IsTrue();
        await Assert.That(HatchDetector.IsHatchName(null, "лючков")).IsTrue();
    }

    [Test]
    public async Task Marker_MatchesNextToDigitsAndSeparators()
    {
        await Assert.That(HatchDetector.IsHatchName("Люк600х600", null)).IsTrue();
        await Assert.That(HatchDetector.IsHatchName("ЛЮК-600", null)).IsTrue();
        await Assert.That(HatchDetector.IsHatchName(null, "Лючок_300х300")).IsTrue();
        await Assert.That(HatchDetector.IsHatchName("Противопожарный люк", null)).IsTrue();
    }

    [Test]
    public async Task SimilarWords_DoNotMarkHatch()
    {
        // A whole word is required: a dormer window («люкарна») or a «люкс» design name is not a hatch.
        await Assert.That(HatchDetector.IsHatchName("Окно-люкарна", null)).IsFalse();
        await Assert.That(HatchDetector.IsHatchName(null, "Окно люкарна 800х800")).IsFalse();
        await Assert.That(HatchDetector.IsHatchName("Дверь люкс", null)).IsFalse();
        await Assert.That(HatchDetector.IsHatchName("Прилюк", null)).IsFalse();
        await Assert.That(HatchDetector.IsHatchName("Люковый", null)).IsFalse();
    }

    [Test]
    public async Task RegularNames_DoNotMarkHatch()
    {
        await Assert.That(HatchDetector.IsHatchName("Дверь металлическая", "ДГ 21-9")).IsFalse();
        await Assert.That(HatchDetector.IsHatchName("Окно", "ОР 15-12")).IsFalse();
        await Assert.That(HatchDetector.IsHatchName(null, null)).IsFalse();
        await Assert.That(HatchDetector.IsHatchName(string.Empty, " ")).IsFalse();
    }
}
