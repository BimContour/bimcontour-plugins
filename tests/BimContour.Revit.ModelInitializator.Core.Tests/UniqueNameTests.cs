using BimContour.Revit.ModelInitializator.Core.Naming;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for unique-name generation.
/// </summary>
public sealed class UniqueNameTests
{
    [Test]
    public async Task FreeName_ReturnsAsIs()
    {
        var unique = new UniqueName().For("Ведомость", new[] { "Другое" });

        await Assert.That(unique).IsEqualTo("Ведомость");
    }

    [Test]
    public async Task ExistingSuffix_SkipsToNextIndex()
    {
        var unique = new UniqueName().For("Ведомость", new[] { "Ведомость", "Ведомость (2)" });

        await Assert.That(unique).IsEqualTo("Ведомость (3)");
    }

    [Test]
    public async Task NameDifferingOnlyByCase_IsTaken()
    {
        var unique = new UniqueName().For("Plan 1", new[] { "plan 1" });

        await Assert.That(unique).IsEqualTo("Plan 1 (2)");
    }
}
