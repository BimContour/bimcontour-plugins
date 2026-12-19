using BimContour.Revit.ModelInitializator.Core.Conflicts;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for name-conflict resolution.
/// </summary>
public sealed class NameConflictTests
{
    private readonly NameConflict _conflict = new NameConflict();

    [Test]
    public async Task Overwrite_KeepsName()
    {
        var decision = _conflict.Resolve("Ведомость", ConflictResolution.Overwrite, new[] { "Ведомость" });

        await Assert.That(decision.Create).IsTrue();
        await Assert.That(decision.Name).IsEqualTo("Ведомость");
    }

    [Test]
    public async Task Skip_SuppressesCreation()
    {
        var decision = _conflict.Resolve("Ведомость", ConflictResolution.Skip, new[] { "Ведомость" });

        await Assert.That(decision.Create).IsFalse();
    }

    [Test]
    public async Task Duplicate_AppendsSuffix()
    {
        var decision = _conflict.Resolve("Ведомость", ConflictResolution.Duplicate, new[] { "Ведомость" });

        await Assert.That(decision.Create).IsTrue();
        await Assert.That(decision.Name).IsEqualTo("Ведомость (2)");
    }
}
