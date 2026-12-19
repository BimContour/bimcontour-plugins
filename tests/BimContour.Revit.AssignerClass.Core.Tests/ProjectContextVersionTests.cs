using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Tests;

/// <summary>
///     The context version takes part in the assignment cache key. It must include the assembled
///     context text (the built-in rules included), the document and the positions, so a prompt change
///     always invalidates the cached assignments.
/// </summary>
public sealed class ProjectContextVersionTests
{
    private const string DocumentKey = "house.rvt:Дом";

    private static readonly ClassifierPosition[] Positions =
    [
        new("21.02.01", "Лестницы и пандусы"),
        new("30.01.01", "Стены")
    ];

    [Test]
    public async Task Version_IsStableForSameInputs()
    {
        var first = ProjectContextVersion.Compute(DocumentKey, Positions, "контекст");
        var second = ProjectContextVersion.Compute(DocumentKey, Positions, "контекст");

        await Assert.That(first).IsEqualTo(second);
        await Assert.That(first.Length).IsEqualTo(64);
    }

    [Test]
    public async Task Version_ChangesWithProjectContext()
    {
        var withoutDefaults = ProjectContextVersion.Compute(DocumentKey, Positions, "пользовательские данные");
        var withDefaults = ProjectContextVersion.Compute(
            DocumentKey, Positions, ProjectContextComposer.Compose([]));

        await Assert.That(withDefaults).IsNotEqualTo(withoutDefaults);
    }

    [Test]
    public async Task Version_ChangesWithDocumentKey()
    {
        var first = ProjectContextVersion.Compute("a.rvt:Дом", Positions, "контекст");
        var second = ProjectContextVersion.Compute("b.rvt:Дом", Positions, "контекст");

        await Assert.That(first).IsNotEqualTo(second);
    }

    [Test]
    public async Task Version_DependsOnPositionsOrder()
    {
        ClassifierPosition[] reversed = [Positions[1], Positions[0]];

        var first = ProjectContextVersion.Compute(DocumentKey, Positions, "контекст");
        var second = ProjectContextVersion.Compute(DocumentKey, reversed, "контекст");

        await Assert.That(first).IsNotEqualTo(second);
    }

    [Test]
    public async Task Version_OfNullContext_IsNotNull()
    {
        var version = ProjectContextVersion.Compute(DocumentKey, Positions, null);

        await Assert.That(version).IsNotNull();
        await Assert.That(version.Length).IsEqualTo(64);
    }

    [Test]
    public async Task Version_NullDocumentKey_Throws()
    {
        await Assert.That(() => ProjectContextVersion.Compute(null!, Positions, "контекст"))
            .Throws<ArgumentNullException>();
    }
}
