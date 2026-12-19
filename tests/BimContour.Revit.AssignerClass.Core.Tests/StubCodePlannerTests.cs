using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class StubCodePlannerTests
{
    [Test]
    public async Task EmptyInput_ProducesEmptyPlan()
    {
        var plan = StubCodePlanner.Build([]);

        await Assert.That(plan.Rows.Count).IsEqualTo(0);
        await Assert.That(plan.TypeWrites.Count).IsEqualTo(0);
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(0);
    }

    [Test]
    public async Task EmptyTypesOfOneType_GetOneTypeWrite()
    {
        var plan = StubCodePlanner.Build([
            new StubCodeTarget(1, "type-1", 100, null),
            new StubCodeTarget(2, "type-1", 100, null)
        ]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(1);
        await Assert.That(plan.TypeWrites[0].TypeId).IsEqualTo("type-1");
        await Assert.That(plan.TypeWrites[0].TypeElementId).IsEqualTo(100);
        await Assert.That(plan.TypeWrites[0].Code).IsEqualTo("999");
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(0);
        await Assert.That(plan.Rows.Count).IsEqualTo(2);
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.WrittenToType);
        await Assert.That(plan.Rows[1].Status).IsEqualTo(WriteStatus.WrittenToType);
        await Assert.That(plan.Rows[0].NewCode).IsEqualTo("999");
    }

    [Test]
    public async Task TypeAlreadyCarryingStub_IsUnchanged()
    {
        var plan = StubCodePlanner.Build([
            new StubCodeTarget(1, "type-1", 100, "999"),
            new StubCodeTarget(2, "type-2", 200, " 999 ")
        ]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(0);
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.Unchanged);
        await Assert.That(plan.Rows[1].Status).IsEqualTo(WriteStatus.Unchanged);
    }

    [Test]
    public async Task TypeWithAnotherCode_IsOverwrittenWithoutDuplicate()
    {
        var plan = StubCodePlanner.Build([
            new StubCodeTarget(1, "type-1", 100, "21.02.01")
        ]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(1);
        await Assert.That(plan.TypeWrites[0].Code).IsEqualTo("999");
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(0);
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.WrittenToType);
    }

    [Test]
    public async Task DistinctTypes_GetOneWriteEachInFirstAppearanceOrder()
    {
        var plan = StubCodePlanner.Build([
            new StubCodeTarget(1, "type-2", 200, null),
            new StubCodeTarget(2, "type-1", 100, null),
            new StubCodeTarget(3, "type-2", 200, null)
        ]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(2);
        await Assert.That(plan.TypeWrites[0].TypeId).IsEqualTo("type-2");
        await Assert.That(plan.TypeWrites[0].TypeElementId).IsEqualTo(200);
        await Assert.That(plan.TypeWrites[1].TypeId).IsEqualTo("type-1");
        await Assert.That(plan.TypeWrites[1].TypeElementId).IsEqualTo(100);
    }

    [Test]
    public async Task ElementWithoutType_IsLeftUnchanged()
    {
        var plan = StubCodePlanner.Build([
            new StubCodeTarget(1, "unresolved", 0, null)
        ]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(0);
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.NoAssignment);
    }

    [Test]
    public async Task CustomStubCode_IsWrittenAndRecognized()
    {
        var plan = StubCodePlanner.Build(
            [
                new StubCodeTarget(1, "type-1", 100, "888"),
                new StubCodeTarget(2, "type-2", 200, "21.02.01")
            ],
            "888");

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(1);
        await Assert.That(plan.TypeWrites[0].TypeId).IsEqualTo("type-2");
        await Assert.That(plan.TypeWrites[0].Code).IsEqualTo("888");
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.Unchanged);
        await Assert.That(plan.Rows[1].Status).IsEqualTo(WriteStatus.WrittenToType);
    }

    [Test]
    public async Task NullTargets_ThrowArgumentNullException()
    {
        await Assert.That(() => StubCodePlanner.Build(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task EmptyStubCode_ThrowsArgumentException()
    {
        await Assert.That(() => StubCodePlanner.Build([], " ")).Throws<ArgumentException>();
    }
}
