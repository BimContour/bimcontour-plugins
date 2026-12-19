using BimContour.Revit.SectionParameter.Core.Naming;

namespace BimContour.Revit.SectionParameter.Core.Tests;

public sealed class RevitNameSanitizerTests
{
    [Test]
    public async Task PlainName_StaysUntouched()
    {
        await Assert.That(RevitNameSanitizer.Sanitize("Секция 1", "Форма")).IsEqualTo("Секция 1");
    }

    [Test]
    public async Task ProhibitedCharacters_BecomeSpaces()
    {
        await Assert.That(RevitNameSanitizer.Sanitize("Секция\\1:2", "Форма")).IsEqualTo("Секция 1 2");
    }

    [Test]
    public async Task RepeatedWhitespace_IsCollapsedAndTrimmed()
    {
        await Assert.That(RevitNameSanitizer.Sanitize("  Секция    1  ", "Форма")).IsEqualTo("Секция 1");
    }

    [Test]
    public async Task EmptyName_ReturnsFallback()
    {
        await Assert.That(RevitNameSanitizer.Sanitize(string.Empty, "Форма")).IsEqualTo("Форма");
        await Assert.That(RevitNameSanitizer.Sanitize("   ", "Форма")).IsEqualTo("Форма");
    }

    [Test]
    public async Task OnlyProhibitedCharacters_ReturnsFallback()
    {
        await Assert.That(RevitNameSanitizer.Sanitize("<>?:", "Форма")).IsEqualTo("Форма");
    }
}
