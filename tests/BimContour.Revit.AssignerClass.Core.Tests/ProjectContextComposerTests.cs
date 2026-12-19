using BimContour.Revit.AssignerClass.Core.Ai;

namespace BimContour.Revit.AssignerClass.Core.Tests;

/// <summary>
///     The composer is the single place that assembles the «Контекст проекта» text for both prompt
///     consumers: the built-in rules always come first, the user files follow in a stable order.
/// </summary>
public sealed class ProjectContextComposerTests
{
    private const string BuiltInHeader = "=== " + ProjectContextDefaults.DisplayName + " ===";

    [Test]
    public async Task Compose_NoUserFiles_ReturnsBuiltInRulesOnly()
    {
        var context = ProjectContextComposer.Compose(null);

        await Assert.That(context).IsNotNull();
        await Assert.That(context!.Contains(ProjectContextDefaults.PromptSection)).IsTrue();
        await Assert.That(CountHeaders(context)).IsEqualTo(1);
    }

    [Test]
    public async Task Compose_EmptyUserFileList_ReturnsBuiltInRulesOnly()
    {
        var context = ProjectContextComposer.Compose(Array.Empty<(string FileName, string? Content)>());

        await Assert.That(context).IsNotNull();
        await Assert.That(CountHeaders(context!)).IsEqualTo(1);
    }

    [Test]
    public async Task Compose_PlacesBuiltInRulesBeforeUserFiles()
    {
        var context = ProjectContextComposer.Compose([("user.md", "проектные данные")]);

        await Assert.That(context).IsNotNull();
        await Assert.That(IndexOf(context!, BuiltInHeader))
            .IsLessThan(IndexOf(context!, "=== user.md ==="));
    }

    [Test]
    public async Task Compose_SortsUserFilesByNameOrdinal()
    {
        var context = ProjectContextComposer.Compose([
            ("b.md", "B"),
            ("a.md", "A")
        ]);

        await Assert.That(context).IsNotNull();
        await Assert.That(IndexOf(context!, "=== a.md ==="))
            .IsLessThan(IndexOf(context!, "=== b.md ==="));
    }

    [Test]
    public async Task Compose_SkipsNullContentAndBlankNames()
    {
        var context = ProjectContextComposer.Compose([
            ("", "пустое имя"),
            ("empty.md", null),
            ("real.md", "данные")
        ]);

        await Assert.That(context).IsNotNull();
        await Assert.That(context!.Contains("real.md")).IsTrue();
        await Assert.That(context.Contains("empty.md")).IsFalse();
        await Assert.That(CountHeaders(context)).IsEqualTo(2);
    }

    [Test]
    public async Task Compose_IsDeterministicForSameInput()
    {
        var first = ProjectContextComposer.Compose([("b.md", "B"), ("a.md", "A")]);
        var second = ProjectContextComposer.Compose([("a.md", "A"), ("b.md", "B")]);

        await Assert.That(first).IsEqualTo(second);
    }

    [Test]
    public async Task Compose_HugeUserFiles_DoNotCutBuiltInRules()
    {
        // The built-in rules are the shared prefix: the length limit must cut the user file first.
        var context = ProjectContextComposer.Compose([("huge.md", new string('ж', 200_000))]);

        await Assert.That(context).IsNotNull();
        await Assert.That(context!.Contains(ProjectContextDefaults.Content)).IsTrue();
        await Assert.That(context.Contains("[контекст обрезан")).IsTrue();
    }

    [Test]
    public async Task Compose_WithoutDefaultsAndWithoutFiles_ReturnsNull()
    {
        var context = ProjectContextComposer.Compose(null, includeDefaults: false);

        await Assert.That(context).IsNull();
    }

    [Test]
    public async Task Compose_WithoutDefaults_ReturnsUserFilesOnly()
    {
        var context = ProjectContextComposer.Compose([("user.md", "данные")], includeDefaults: false);

        await Assert.That(context).IsNotNull();
        await Assert.That(context!.Contains(BuiltInHeader)).IsFalse();
        await Assert.That(context.Contains("=== user.md ===")).IsTrue();
    }

    [Test]
    public async Task Compose_ResultIsIdempotentUnderPrepare()
    {
        var context = ProjectContextComposer.Compose([("user.md", "данные")]);

        await Assert.That(PromptBuilder.PrepareProjectContext(context!)).IsEqualTo(context);
    }

    private static int CountHeaders(string context) =>
        context.Split('\n').Count(line => line.StartsWith("=== ", StringComparison.Ordinal));

    private static int IndexOf(string context, string value) =>
        context.IndexOf(value, StringComparison.Ordinal);
}
