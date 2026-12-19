using BimContour.Revit.LinkedElementFinder.Core.Naming;

namespace BimContour.Revit.LinkedElementFinder.Core.Tests;

public sealed class ViewNameBuilderTests
{
    [Test]
    public async Task Sanitize_ReplacesEveryForbiddenCharacter()
    {
        var sanitized = ViewNameBuilder.Sanitize("a\\b/c:d*e?f\"g<h>i|j");

        await Assert.That(sanitized).IsEqualTo("a-b-c-d-e-f-g-h-i-j");
    }

    [Test]
    public async Task Sanitize_ReplacesTabsAndLineBreaks()
    {
        var sanitized = ViewNameBuilder.Sanitize("a\tb\r\nc");

        await Assert.That(sanitized).IsEqualTo("a-b--c");
    }

    [Test]
    public async Task Sanitize_CollapsesWhitespaceAndTrimsEnds()
    {
        var sanitized = ViewNameBuilder.Sanitize("  Связь   АР  ");

        await Assert.That(sanitized).IsEqualTo("Связь АР");
    }

    [Test]
    public async Task Sanitize_KeepsOrdinaryPunctuation()
    {
        // Guillemets, the em dash and brackets are legal in a Revit view name — only the forbidden
        // set is replaced.
        const string name = "Связь «АР» (основная) — 2";

        await Assert.That(ViewNameBuilder.Sanitize(name)).IsEqualTo(name);
    }

    [Test]
    public async Task Sanitize_EmptyOrNull_ReturnsEmpty()
    {
        await Assert.That(ViewNameBuilder.Sanitize(null)).IsEqualTo(string.Empty);
        await Assert.That(ViewNameBuilder.Sanitize(string.Empty)).IsEqualTo(string.Empty);
        await Assert.That(ViewNameBuilder.Sanitize("   ")).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Sanitize_TruncatesToMaxLength()
    {
        var sanitized = ViewNameBuilder.Sanitize(new string('a', ViewNameBuilder.MaxLength + 50));

        await Assert.That(sanitized.Length).IsEqualTo(ViewNameBuilder.MaxLength);
    }

    [Test]
    public async Task Sanitize_TruncationDoesNotLeaveATrailingSpace()
    {
        // 99 characters + a separating space + one more character: exactly the cut point.
        var input = new string('a', 99) + " b";

        var sanitized = ViewNameBuilder.Sanitize(input);

        await Assert.That(sanitized.Length).IsEqualTo(99);
        await Assert.That(sanitized.EndsWith(' ')).IsFalse();
    }

    [Test]
    public async Task Build_IncludesPrefixSourceAndId()
    {
        var name = ViewNameBuilder.Build("Поиск", "Связь АР", 123);

        await Assert.That(name).IsEqualTo("Поиск — Связь АР — ID 123");
    }

    [Test]
    public async Task Build_OmitsSourceForABatchView()
    {
        await Assert.That(ViewNameBuilder.Build("Поиск", null, 0)).IsEqualTo("Поиск");
        await Assert.That(ViewNameBuilder.Build("Поиск", "   ", 0)).IsEqualTo("Поиск");
    }

    [Test]
    public async Task Build_OmitsNonPositiveId()
    {
        await Assert.That(ViewNameBuilder.Build("Поиск", "Связь", 0)).IsEqualTo("Поиск — Связь");
        await Assert.That(ViewNameBuilder.Build("Поиск", "Связь", -5)).IsEqualTo("Поиск — Связь");
    }

    [Test]
    public async Task Build_ReturnsEmpty_WhenNothingUsableIsGiven()
    {
        await Assert.That(ViewNameBuilder.Build(null, null, 0)).IsEqualTo(string.Empty);
        await Assert.That(ViewNameBuilder.Build(string.Empty, string.Empty, -1)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Build_SanitizesEveryPart()
    {
        var name = ViewNameBuilder.Build("П:оиск", "С:вязь", 5);

        await Assert.That(name).IsEqualTo("П-оиск — С-вязь — ID 5");
    }

    [Test]
    public async Task Build_KeepsLarge64BitIds()
    {
        var name = ViewNameBuilder.Build("Поиск", null, 1234567890123);

        await Assert.That(name).IsEqualTo("Поиск — ID 1234567890123");
    }

    [Test]
    public async Task EnsureUnique_FreeName_IsReturnedAsIs()
    {
        var name = ViewNameBuilder.EnsureUnique("Поиск в связях", ["Другой вид"]);

        await Assert.That(name).IsEqualTo("Поиск в связях");
    }

    [Test]
    public async Task EnsureUnique_TakenName_GetsSuffix2()
    {
        var name = ViewNameBuilder.EnsureUnique("Поиск в связях", ["Поиск в связях"]);

        await Assert.That(name).IsEqualTo("Поиск в связях (2)");
    }

    [Test]
    public async Task EnsureUnique_TakenSuffixes_AreSkipped()
    {
        var name = ViewNameBuilder.EnsureUnique("Вид", ["Вид", "Вид (2)"]);

        await Assert.That(name).IsEqualTo("Вид (3)");
    }

    [Test]
    public async Task EnsureUnique_IsCaseInsensitive()
    {
        // Revit treats view names case-insensitively, so «VIEW» must collide with «view».
        var name = ViewNameBuilder.EnsureUnique("VIEW", ["view"]);

        await Assert.That(name).IsEqualTo("VIEW (2)");
    }

    [Test]
    public async Task EnsureUnique_NullExistingNames_ReturnsCandidate()
    {
        await Assert.That(ViewNameBuilder.EnsureUnique("Вид", null!)).IsEqualTo("Вид");
    }

    [Test]
    public async Task EnsureUnique_EmptyExistingNames_AreIgnored()
    {
        var name = ViewNameBuilder.EnsureUnique("Вид", [string.Empty]);

        await Assert.That(name).IsEqualTo("Вид");
    }

    [Test]
    public async Task EnsureUnique_SuffixKeepsTheNameWithinMaxLength()
    {
        var candidate = new string('a', ViewNameBuilder.MaxLength);

        var name = ViewNameBuilder.EnsureUnique(candidate, [candidate]);

        await Assert.That(name.Length).IsEqualTo(ViewNameBuilder.MaxLength);
        await Assert.That(name.EndsWith(" (2)", StringComparison.Ordinal)).IsTrue();
        await Assert.That(name.Substring(0, ViewNameBuilder.MaxLength - " (2)".Length))
            .IsEqualTo(new string('a', ViewNameBuilder.MaxLength - " (2)".Length));
    }
}
