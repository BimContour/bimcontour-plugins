using BimContour.Revit.ModelInitializator.Core.Naming;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for sanitizing names Revit would reject.
/// </summary>
public sealed class RevitNameTests
{
    [Test]
    public async Task ValidName_IsUnchanged()
    {
        await Assert.That(RevitName.Sanitize("План этажа 1")).IsEqualTo("План этажа 1");
    }

    [Test]
    public async Task ProhibitedCharacters_AreReplacedAndCollapsed()
    {
        var sanitized = RevitName.Sanitize("[v2] Шаблоны_КС-ПРО_R20");

        await Assert.That(sanitized).IsEqualTo("v2 Шаблоны_КС-ПРО_R20");
    }

    [Test]
    public async Task ProhibitedCharacters_InsideName_BecomeSingleSpaces()
    {
        var sanitized = RevitName.Sanitize("План: {A} | B; C <D> ? `E` ~F \\G");

        await Assert.That(sanitized).IsEqualTo("План A B C D E F G");
    }

    [Test]
    public async Task EmptyOrOnlyProhibited_BecomesDefaultFallback()
    {
        await Assert.That(RevitName.Sanitize("   ")).IsEqualTo("Вид");
        await Assert.That(RevitName.Sanitize("[]{}")).IsEqualTo("Вид");
    }

    [Test]
    public async Task EmptyOrOnlyProhibited_BecomesGivenFallback()
    {
        await Assert.That(RevitName.Sanitize("   ", "Спецификация")).IsEqualTo("Спецификация");
        await Assert.That(RevitName.Sanitize("[]{}", "Шаблон")).IsEqualTo("Шаблон");
    }

    [Test]
    public async Task TabsAndLineBreademo_AreCollapsedLikeSpaces()
    {
        var sanitized = RevitName.Sanitize("План\tэтажа\n1\r\n\t2");

        await Assert.That(sanitized).IsEqualTo("План этажа 1 2");
    }
}
