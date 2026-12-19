using BimContour.Revit.AssignerClass.Core.Ai;

namespace BimContour.Revit.AssignerClass.Core.Tests;

/// <summary>
///     The built-in rules are the plugin's default «Контекст проекта»: they must be embedded in the
///     Core assembly, normalized for a deterministic prompt and free of the context format markers
///     that the pipeline parses.
/// </summary>
public sealed class ProjectContextDefaultsTests
{
    [Test]
    public async Task Content_IsEmbeddedAndNotEmpty()
    {
        var content = ProjectContextDefaults.Content;

        await Assert.That(content.Length).IsGreaterThan(500);
    }

    [Test]
    public async Task Content_IsCompactEnoughForPrompt()
    {
        // A hard ceiling against a bloated rules text: the built-in rules are sent on every request.
        await Assert.That(ProjectContextDefaults.Content.Length).IsLessThan(20_000);
    }

    [Test]
    public async Task Resource_IsEmbeddedInCoreAssembly()
    {
        var names = typeof(ProjectContextDefaults).Assembly.GetManifestResourceNames();

        await Assert.That(names.Any(name => name == ProjectContextDefaults.ResourceName)).IsTrue();
    }

    [Test]
    public async Task Content_HasNormalizedLineEndingsAndNoBom()
    {
        var content = ProjectContextDefaults.Content;

        await Assert.That(content.Contains('\r')).IsFalse();
        await Assert.That(content.Contains('\uFEFF')).IsFalse();
        await Assert.That(content.EndsWith("\n", StringComparison.Ordinal)).IsTrue();
        await Assert.That(content.EndsWith("\n\n", StringComparison.Ordinal)).IsFalse();
    }

    [Test]
    public async Task Content_DoesNotContainPromptFormatMarkers()
    {
        var content = ProjectContextDefaults.Content;

        // The data marker closes a fenced block and a "=== " line is the context file separator.
        await Assert.That(content.Contains(PromptBuilder.DataEndMarker)).IsFalse();
        await Assert.That(content.Split('\n').Any(line => line.StartsWith("=== ", StringComparison.Ordinal)))
            .IsFalse();
    }

    [Test]
    public async Task Content_ContainsUniversalRules()
    {
        var content = ProjectContextDefaults.Content;

        await Assert.That(content.Contains("Код по классификатору")).IsTrue();
        await Assert.That(content.Contains("позиций")).IsTrue();
        await Assert.That(content.Contains("Описание по классификатору")).IsTrue();
        await Assert.That(content.Contains("999")).IsTrue();
        await Assert.That(content.Contains("не рассчитывается")).IsTrue();
    }

    [Test]
    public async Task PromptSection_HeaderMatchesDisplayName()
    {
        var header = $"=== {ProjectContextDefaults.DisplayName} ===\n";

        await Assert.That(ProjectContextDefaults.PromptSection.StartsWith(header, StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(ProjectContextDefaults.PromptSection.Contains(ProjectContextDefaults.Content))
            .IsTrue();
    }

    [Test]
    public async Task Content_IsStableBetweenCalls()
    {
        await Assert.That(ReferenceEquals(
            ProjectContextDefaults.Content, ProjectContextDefaults.Content)).IsTrue();
    }

    [Test]
    public async Task Normalize_ConvertsLineEndingsAndTrimsTrailingBlankLines()
    {
        await Assert.That(ProjectContextDefaults.Normalize("a\r\nb\rc\n\n\n")).IsEqualTo("a\nb\nc\n");
    }
}
