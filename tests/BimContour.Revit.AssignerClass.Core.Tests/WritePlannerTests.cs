using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class WritePlannerTests
{
    [Test]
    public async Task EmptyInput_ProducesEmptyPlan()
    {
        var plan = WritePlanner.Build([]);

        await Assert.That(plan.Rows.Count).IsEqualTo(0);
        await Assert.That(plan.TypeWrites.Count).IsEqualTo(0);
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(0);
    }

    [Test]
    public async Task SameCodeOnEmptyType_WritesToType()
    {
        var plan = WritePlanner.Build([
            (Descriptor(1, "type-1"), "21.02.01"),
            (Descriptor(2, "type-1"), "21.02.01")
        ]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(1);
        await Assert.That(plan.TypeWrites[0].TypeId).IsEqualTo("type-1");
        await Assert.That(plan.TypeWrites[0].TypeElementId).IsEqualTo(100);
        await Assert.That(plan.TypeWrites[0].Code).IsEqualTo("21.02.01");
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(0);
        await Assert.That(plan.Rows.Count).IsEqualTo(2);
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.WrittenToType);
        await Assert.That(plan.Rows[1].Status).IsEqualTo(WriteStatus.WrittenToType);
    }

    [Test]
    public async Task DivergingCodesOnEmptyType_DuplicatesTypePerCode()
    {
        var plan = WritePlanner.Build([
            (Descriptor(1, "type-1"), "21.02.01"),
            (Descriptor(2, "type-1"), "30.01.01"),
            (Descriptor(3, "type-1"), "21.02.01")
        ]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(0);
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(2);
        await Assert.That(plan.TypeDuplicates[0].Code).IsEqualTo("21.02.01");
        await Assert.That(plan.TypeDuplicates[0].TypeElementId).IsEqualTo(100);
        await Assert.That(plan.TypeDuplicates[0].ElementIds.Count).IsEqualTo(2);
        await Assert.That(plan.TypeDuplicates[0].ElementIds[0]).IsEqualTo(1);
        await Assert.That(plan.TypeDuplicates[0].ElementIds[1]).IsEqualTo(3);
        await Assert.That(plan.TypeDuplicates[1].Code).IsEqualTo("30.01.01");
        await Assert.That(plan.TypeDuplicates[1].ElementIds.Count).IsEqualTo(1);

        foreach (var row in plan.Rows)
            await Assert.That(row.Status).IsEqualTo(WriteStatus.DuplicatedType);
    }

    [Test]
    public async Task OccupiedType_DuplicatesOnlyDifferingCode()
    {
        var plan = WritePlanner.Build([
            (Descriptor(1, "type-1", "30.01.01"), "30.01.01"),
            (Descriptor(2, "type-1", "30.01.01"), "21.02.01")
        ]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(0);
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(1);
        await Assert.That(plan.TypeDuplicates[0].Code).IsEqualTo("21.02.01");
        await Assert.That(plan.TypeDuplicates[0].ElementIds.Count).IsEqualTo(1);
        await Assert.That(plan.TypeDuplicates[0].ElementIds[0]).IsEqualTo(2);
        await Assert.That(plan.TypeDuplicates[0].BaseTypeName).IsEqualTo("Тип");
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.Unchanged);
        await Assert.That(plan.Rows[1].Status).IsEqualTo(WriteStatus.DuplicatedType);
    }

    [Test]
    public async Task OccupiedType_TwoDivergingCodes_DuplicatesEachCode()
    {
        var plan = WritePlanner.Build([
            (Descriptor(1, "type-1", "30.01.01"), "21.02.01"),
            (Descriptor(2, "type-1", "30.01.01"), "30.02.01")
        ]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(0);
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(2);
        await Assert.That(plan.TypeDuplicates[0].Code).IsEqualTo("21.02.01");
        await Assert.That(plan.TypeDuplicates[0].ElementIds[0]).IsEqualTo(1);
        await Assert.That(plan.TypeDuplicates[1].Code).IsEqualTo("30.02.01");
        await Assert.That(plan.TypeDuplicates[1].ElementIds[0]).IsEqualTo(2);
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.DuplicatedType);
        await Assert.That(plan.Rows[1].Status).IsEqualTo(WriteStatus.DuplicatedType);
    }

    [Test]
    public async Task InvisibleFormatCharacters_AreIgnoredWhenComparing()
    {
        var plan = WritePlanner.Build([
            (Descriptor(1, "type-1", "A10​10200"), "A1010200"),
            (Descriptor(2, "type-1", "A10​10200"), "A1010200")
        ]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(0);
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(0);
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.Unchanged);
        await Assert.That(plan.Rows[0].CurrentCode).IsEqualTo("A1010200");
        await Assert.That(plan.Rows[0].NewCode).IsEqualTo("A1010200");
        await Assert.That(plan.Rows[1].Status).IsEqualTo(WriteStatus.Unchanged);
    }

    [Test]
    public async Task WhitespaceCodes_AreTrimmedBeforeComparisonAndWrite()
    {
        var plan = WritePlanner.Build([
            (Descriptor(1, "type-1", " 30.01.01 "), " 30.01.01 "),
            (Descriptor(2, "type-1", " 30.01.01 "), "  21.02.01  ")
        ]);

        await Assert.That(plan.Rows[0].CurrentCode).IsEqualTo("30.01.01");
        await Assert.That(plan.Rows[0].NewCode).IsEqualTo("30.01.01");
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.Unchanged);
        await Assert.That(plan.Rows[1].NewCode).IsEqualTo("21.02.01");
        await Assert.That(plan.Rows[1].Status).IsEqualTo(WriteStatus.DuplicatedType);
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(1);
        await Assert.That(plan.TypeDuplicates[0].Code).IsEqualTo("21.02.01");
    }

    [Test]
    public async Task PartialMatch_KeepsMatchingRowsUnchanged()
    {
        var plan = WritePlanner.Build([
            (Descriptor(1, "type-1", "30.01.01"), "30.01.01"),
            (Descriptor(2, "type-1", "30.01.01"), "21.02.01"),
            (Descriptor(3, "type-1", "30.01.01"), "30.01.01")
        ]);

        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(1);
        await Assert.That(plan.TypeDuplicates[0].ElementIds.Count).IsEqualTo(1);
        await Assert.That(plan.TypeDuplicates[0].ElementIds[0]).IsEqualTo(2);

        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.Unchanged);
        await Assert.That(plan.Rows[1].Status).IsEqualTo(WriteStatus.DuplicatedType);
        await Assert.That(plan.Rows[2].Status).IsEqualTo(WriteStatus.Unchanged);
    }

    [Test]
    public async Task MissingCode_PreventsTypeWriteAndDuplicatesCodedElements()
    {
        var plan = WritePlanner.Build([
            (Descriptor(1, "type-1"), "21.02.01"),
            (Descriptor(2, "type-1"), null),
            (Descriptor(3, "type-1"), "")
        ]);

        // An uncoded element would silently inherit a type write, so the coded element gets a
        // duplicate and the uncoded ones stay untouched.
        await Assert.That(plan.TypeWrites.Count).IsEqualTo(0);
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(1);
        await Assert.That(plan.TypeDuplicates[0].Code).IsEqualTo("21.02.01");
        await Assert.That(plan.TypeDuplicates[0].ElementIds.Count).IsEqualTo(1);
        await Assert.That(plan.TypeDuplicates[0].ElementIds[0]).IsEqualTo(1);
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.DuplicatedType);
        await Assert.That(plan.Rows[1].Status).IsEqualTo(WriteStatus.NoAssignment);
        await Assert.That(plan.Rows[1].NewCode).IsNull();
        await Assert.That(plan.Rows[2].Status).IsEqualTo(WriteStatus.NoAssignment);
    }

    [Test]
    public async Task EmptyType_TwoCodedAndOneNull_DuplicatesCodedAndLeavesNull()
    {
        var plan = WritePlanner.Build([
            (Descriptor(1, "type-1"), "21.02.01"),
            (Descriptor(2, "type-1"), "21.02.01"),
            (Descriptor(3, "type-1"), null)
        ]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(0);
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(1);
        await Assert.That(plan.TypeDuplicates[0].Code).IsEqualTo("21.02.01");
        await Assert.That(plan.TypeDuplicates[0].ElementIds.Count).IsEqualTo(2);
        await Assert.That(plan.TypeDuplicates[0].ElementIds[0]).IsEqualTo(1);
        await Assert.That(plan.TypeDuplicates[0].ElementIds[1]).IsEqualTo(2);
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.DuplicatedType);
        await Assert.That(plan.Rows[1].Status).IsEqualTo(WriteStatus.DuplicatedType);
        await Assert.That(plan.Rows[2].Status).IsEqualTo(WriteStatus.NoAssignment);
        await Assert.That(plan.Rows[2].NewCode).IsNull();
    }

    [Test]
    public async Task RowsFollowSubmissionOrderAndGroupsFollowFirstAppearance()
    {
        var plan = WritePlanner.Build([
            (Descriptor(1, "type-a"), "21.02.01"),
            (Descriptor(2, "type-b"), "21.02.01"),
            (Descriptor(3, "type-a"), "21.02.01")
        ]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(2);
        await Assert.That(plan.TypeWrites[0].TypeId).IsEqualTo("type-a");
        await Assert.That(plan.TypeWrites[1].TypeId).IsEqualTo("type-b");
        await Assert.That(plan.Rows[0].ElementId).IsEqualTo(1);
        await Assert.That(plan.Rows[1].ElementId).IsEqualTo(2);
        await Assert.That(plan.Rows[2].ElementId).IsEqualTo(3);
    }

    [Test]
    public async Task OverwriteOption_WritesOccupiedTypeInPlace()
    {
        var plan = WritePlanner.Build(
            [
                (Descriptor(1, "type-1", "30.01.01"), "21.02.01"),
                (Descriptor(2, "type-1", "30.01.01"), "21.02.01")
            ],
            overwriteExistingTypeCodes: true);

        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(0);
        await Assert.That(plan.TypeWrites.Count).IsEqualTo(1);
        await Assert.That(plan.TypeWrites[0].Code).IsEqualTo("21.02.01");
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.WrittenToType);
        await Assert.That(plan.Rows[1].Status).IsEqualTo(WriteStatus.WrittenToType);
    }

    [Test]
    public async Task OverwriteOption_SameCodeLeavesTypeUnchanged()
    {
        var plan = WritePlanner.Build(
            [(Descriptor(1, "type-1", "21.02.01"), "21.02.01")],
            overwriteExistingTypeCodes: true);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(0);
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(0);
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.Unchanged);
    }

    [Test]
    public async Task StubCode_OverwritesOccupiedTypeWithoutDuplicate()
    {
        var plan = WritePlanner.Build([
            (Descriptor(1, "type-1", "30.01.01"), "999"),
            (Descriptor(2, "type-1", "30.01.01"), "999")
        ]);

        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(0);
        await Assert.That(plan.TypeWrites.Count).IsEqualTo(1);
        await Assert.That(plan.TypeWrites[0].Code).IsEqualTo("999");
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.WrittenToType);
        await Assert.That(plan.Rows[1].Status).IsEqualTo(WriteStatus.WrittenToType);
    }

    [Test]
    public async Task StubCode_OnAlreadyStubbedType_IsUnchanged()
    {
        var plan = WritePlanner.Build([(Descriptor(1, "type-1", "999"), "999")]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(0);
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(0);
        await Assert.That(plan.Rows[0].Status).IsEqualTo(WriteStatus.Unchanged);
    }

    [Test]
    public async Task StubCode_MixedWithRealCode_FollowsTheRegularDuplicatePath()
    {
        var plan = WritePlanner.Build([
            (Descriptor(1, "type-1"), "999"),
            (Descriptor(2, "type-1"), "21.02.01")
        ]);

        await Assert.That(plan.TypeWrites.Count).IsEqualTo(0);
        await Assert.That(plan.TypeDuplicates.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Summary_CountsEveryOutcome()
    {
        var plan = WritePlanner.Build([
            // type-a: empty, one code -> type write, 2 elements.
            (Descriptor(1, "type-a"), "21.02.01"),
            (Descriptor(2, "type-a"), "21.02.01"),
            // type-b: occupied, one unchanged and one duplicate.
            (Descriptor(3, "type-b", "30.01.01"), "30.01.01"),
            (Descriptor(4, "type-b", "30.01.01"), "21.02.01"),
            // type-c: empty, one coded and one without a code -> duplicate plus no assignment.
            (Descriptor(5, "type-c"), "30.01.01"),
            (Descriptor(6, "type-c"), null),
            // type-d: no assignments at all.
            (Descriptor(7, "type-d"), null)
        ]);

        var summary = AssignApplySummary.From(plan);

        await Assert.That(summary.WrittenToTypeCount).IsEqualTo(2);
        await Assert.That(summary.DuplicatedTypeCount).IsEqualTo(2);
        await Assert.That(summary.UnchangedCount).IsEqualTo(1);
        await Assert.That(summary.NoAssignmentCount).IsEqualTo(2);
        await Assert.That(summary.FailedCount).IsEqualTo(0);
        await Assert.That(summary.AppliedCount).IsEqualTo(4);
        await Assert.That(summary.TypesWritten).IsEqualTo(1);
        await Assert.That(summary.TypesDuplicated).IsEqualTo(2);
        await Assert.That(summary.Elements).IsEqualTo(7);
    }

    private static ElementDescriptor Descriptor(long elementId, string typeId, string? currentCode = null)
    {
        return new ElementDescriptor(
            elementId, typeId, "OST_Walls", "Стены", "Семейство", "Тип", currentCode,
            typeElementId: 100);
    }
}
