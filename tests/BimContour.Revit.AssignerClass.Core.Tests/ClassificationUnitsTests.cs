using System.Globalization;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class ClassificationUnitsTests
{
    private const string WallsCode = "21.02.01";
    private const string DoorsCode = "30.01.01";

    [Test]
    public async Task Unit_Ctor_ExposesKeyRepresentativeAndElements()
    {
        var first = Descriptor(1, "type-wall");
        var second = Descriptor(2, "type-wall");
        ElementDescriptor[] elements = [first, second];

        var unit = new ClassificationUnit("type-wall", first, elements);

        await Assert.That(unit.Key).IsEqualTo("type-wall");
        await Assert.That(ReferenceEquals(unit.Representative, first)).IsTrue();
        await Assert.That(unit.Elements.Count).IsEqualTo(2);
        await Assert.That(unit.ElementCount).IsEqualTo(2);
        await Assert.That(ReferenceEquals(unit.Elements[1], second)).IsTrue();
    }

    [Test]
    public async Task Unit_SingleElement_ElementCountIsOne()
    {
        var descriptor = Descriptor(1, "type-wall");

        var unit = new ClassificationUnit("type-wall", descriptor, [descriptor]);

        await Assert.That(unit.Elements.Count).IsEqualTo(1);
        await Assert.That(unit.ElementCount).IsEqualTo(1);
    }

    [Test]
    public async Task Unit_InvalidArguments_Throw()
    {
        var descriptor = Descriptor(1, "type-wall");

        await Assert.That(() => new ClassificationUnit(null!, descriptor, [descriptor]))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new ClassificationUnit(string.Empty, descriptor, [descriptor]))
            .Throws<ArgumentException>();
        await Assert.That(() => new ClassificationUnit("type-wall", null!, [descriptor]))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new ClassificationUnit("type-wall", descriptor, null!))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new ClassificationUnit("type-wall", descriptor, []))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Expansion_Ctor_ExposesPairsAndCounters()
    {
        var first = Descriptor(1, "type-wall");
        var second = Descriptor(2, "type-door");
        var assignments = Pairs((first, WallsCode), (second, null));

        var expansion = new ClassificationExpansion(assignments, 1, 1);

        await Assert.That(expansion.Assignments.Count).IsEqualTo(2);
        await Assert.That(ReferenceEquals(expansion.Assignments[0].Descriptor, first)).IsTrue();
        await Assert.That(expansion.Assignments[0].Code).IsEqualTo(WallsCode);
        await Assert.That(expansion.Assignments[1].Code).IsNull();
        await Assert.That(expansion.ProcessedElements).IsEqualTo(1);
        await Assert.That(expansion.ProcessedUnits).IsEqualTo(1);
    }

    [Test]
    public async Task Expansion_Empty_HasZeroPairsAndCounters()
    {
        var expansion = new ClassificationExpansion([], 0, 0);

        await Assert.That(expansion.Assignments.Count).IsEqualTo(0);
        await Assert.That(expansion.ProcessedElements).IsEqualTo(0);
        await Assert.That(expansion.ProcessedUnits).IsEqualTo(0);
    }

    [Test]
    public async Task Expansion_InvalidArguments_Throw()
    {
        await Assert.That(() => new ClassificationExpansion(null!, 0, 0))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new ClassificationExpansion([], -1, 0))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new ClassificationExpansion([], 0, -1))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Expand_NullArguments_Throw()
    {
        await Assert.That(() => ClassificationUnits.Expand(null!, [], [], true))
            .Throws<ArgumentNullException>();
        await Assert.That(() => ClassificationUnits.Expand([], null!, [], true))
            .Throws<ArgumentNullException>();
        await Assert.That(() => ClassificationUnits.Expand([], [], null!, true))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Build_NullEligible_Throws()
    {
        await Assert.That(() => ClassificationUnits.Build(null!, false))
            .Throws<ArgumentNullException>();
        await Assert.That(() => ClassificationUnits.Build(null!, true))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Build_EmptyEligible_ReturnsEmptyUnits()
    {
        var byElement = ClassificationUnits.Build([], false);
        var byType = ClassificationUnits.Build([], true);

        await Assert.That(byElement.Count).IsEqualTo(0);
        await Assert.That(byType.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Build_ByElement_OneUnitPerDescriptorInInputOrder()
    {
        var first = Descriptor(1, "type-wall");
        var second = Descriptor(2, "type-door");
        var third = Descriptor(3, "type-wall");
        ElementDescriptor[] eligible = [first, second, third];

        var units = ClassificationUnits.Build(eligible, false);

        await Assert.That(units.Count).IsEqualTo(3);

        for (var index = 0; index < units.Count; index++)
        {
            await Assert.That(ReferenceEquals(units[index].Representative, eligible[index])).IsTrue();
            await Assert.That(units[index].Elements.Count).IsEqualTo(1);
            await Assert.That(ReferenceEquals(units[index].Elements[0], eligible[index])).IsTrue();
            await Assert.That(units[index].ElementCount).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Build_ByType_KeyIsTypeId()
    {
        var descriptor = Descriptor(42, "type-wall");

        var units = ClassificationUnits.Build([descriptor], true);

        await Assert.That(units[0].Key).IsEqualTo("type-wall");
    }

    [Test]
    public async Task Build_ByElement_KeyIsElementId()
    {
        var descriptor = Descriptor(42, "type-wall");

        var units = ClassificationUnits.Build([descriptor], false);

        await Assert.That(units[0].Key).IsEqualTo(ElementKey(descriptor));
    }

    [Test]
    public async Task Build_ByType_GroupsInstancesOfOneTypeInFirstSeenOrder()
    {
        var wallFirst = Descriptor(1, "type-wall");
        var doorFirst = Descriptor(2, "type-door");
        var wallSecond = Descriptor(3, "type-wall", typeElementId: 201);
        var doorSecond = Descriptor(4, "type-door");
        var wallThird = Descriptor(5, "type-wall");
        ElementDescriptor[] eligible = [wallFirst, doorFirst, wallSecond, doorSecond, wallThird];

        var units = ClassificationUnits.Build(eligible, true);

        await Assert.That(units.Count).IsEqualTo(2);

        await Assert.That(ReferenceEquals(units[0].Representative, wallFirst)).IsTrue();
        await Assert.That(units[0].ElementCount).IsEqualTo(3);
        await Assert.That(units[0].Elements.Count).IsEqualTo(3);
        await Assert.That(ReferenceEquals(units[0].Elements[0], wallFirst)).IsTrue();
        await Assert.That(ReferenceEquals(units[0].Elements[1], wallSecond)).IsTrue();
        await Assert.That(ReferenceEquals(units[0].Elements[2], wallThird)).IsTrue();

        await Assert.That(ReferenceEquals(units[1].Representative, doorFirst)).IsTrue();
        await Assert.That(units[1].ElementCount).IsEqualTo(2);
        await Assert.That(units[1].Elements.Count).IsEqualTo(2);
        await Assert.That(ReferenceEquals(units[1].Elements[0], doorFirst)).IsTrue();
        await Assert.That(ReferenceEquals(units[1].Elements[1], doorSecond)).IsTrue();

        await Assert.That(units[0].Key).IsEqualTo("type-wall");
        await Assert.That(units[1].Key).IsEqualTo("type-door");
        await Assert.That(units[0].Key).IsNotEqualTo(units[1].Key);
    }

    [Test]
    public async Task Build_ByType_DistinctTypesGetDistinctKeys()
    {
        var first = Descriptor(1, "type-wall");
        var second = Descriptor(2, "type-door");
        var third = Descriptor(3, "type-window");
        ElementDescriptor[] eligible = [first, second, third];

        var units = ClassificationUnits.Build(eligible, true);

        await Assert.That(units.Count).IsEqualTo(3);
        await Assert.That(units.Select(unit => unit.Key).Distinct(StringComparer.Ordinal).Count()).IsEqualTo(3);
    }

    [Test]
    public async Task Build_ByType_EmptyTypeIdDoesNotMergeInstances()
    {
        var first = Descriptor(1, string.Empty);
        var second = Descriptor(2, string.Empty);
        var typed = Descriptor(3, "type-wall");
        ElementDescriptor[] eligible = [first, second, typed];

        var units = ClassificationUnits.Build(eligible, true);

        await Assert.That(units.Count).IsEqualTo(3);

        foreach (var unit in units)
        {
            await Assert.That(unit.Elements.Count).IsEqualTo(1);
            await Assert.That(unit.ElementCount).IsEqualTo(1);
        }

        await Assert.That(ReferenceEquals(units[0].Representative, first)).IsTrue();
        await Assert.That(ReferenceEquals(units[1].Representative, second)).IsTrue();
        await Assert.That(ReferenceEquals(units[2].Representative, typed)).IsTrue();

        await Assert.That(units[0].Key).IsEqualTo(ElementKey(first));
        await Assert.That(units[1].Key).IsEqualTo(ElementKey(second));
        await Assert.That(units[2].Key).IsEqualTo("type-wall");
        await Assert.That(units[0].Key).IsNotEqualTo(units[1].Key);
    }

    [Test]
    public async Task Expand_AllUnitsProcessed_ReturnsPairsInEligibleOrder()
    {
        var wallFirst = Descriptor(1, "type-wall");
        var door = Descriptor(2, "type-door");
        var wallSecond = Descriptor(3, "type-wall");
        ElementDescriptor[] eligible = [wallFirst, door, wallSecond];
        var units = ClassificationUnits.Build(eligible, true);
        ElementCodeAssignment?[] assignments =
        [
            Code(wallFirst.ElementId, WallsCode),
            Code(door.ElementId, DoorsCode)
        ];

        var expansion = ClassificationUnits.Expand(eligible, units, assignments, true);

        await Assert.That(expansion.ProcessedUnits).IsEqualTo(2);
        await Assert.That(expansion.ProcessedElements).IsEqualTo(3);
        await Assert.That(expansion.Assignments.Count).IsEqualTo(3);

        await Assert.That(ReferenceEquals(expansion.Assignments[0].Descriptor, wallFirst)).IsTrue();
        await Assert.That(ReferenceEquals(expansion.Assignments[1].Descriptor, door)).IsTrue();
        await Assert.That(ReferenceEquals(expansion.Assignments[2].Descriptor, wallSecond)).IsTrue();

        await Assert.That(expansion.Assignments[0].Code).IsEqualTo(WallsCode);
        await Assert.That(expansion.Assignments[1].Code).IsEqualTo(DoorsCode);
        await Assert.That(expansion.Assignments[2].Code).IsEqualTo(WallsCode);
    }

    [Test]
    public async Task Expand_ProcessedUnitWithoutCode_KeepsPairsWithNullCode()
    {
        var wallFirst = Descriptor(1, "type-wall");
        var door = Descriptor(2, "type-door");
        var wallSecond = Descriptor(3, "type-wall");
        ElementDescriptor[] eligible = [wallFirst, door, wallSecond];
        var units = ClassificationUnits.Build(eligible, true);
        ElementCodeAssignment?[] assignments =
        [
            Code(wallFirst.ElementId, WallsCode),
            Code(door.ElementId, null)
        ];

        var expansion = ClassificationUnits.Expand(eligible, units, assignments, true);

        await Assert.That(expansion.ProcessedUnits).IsEqualTo(2);
        await Assert.That(expansion.ProcessedElements).IsEqualTo(3);
        await Assert.That(expansion.Assignments.Count).IsEqualTo(3);

        await Assert.That(expansion.Assignments[0].Code).IsEqualTo(WallsCode);
        await Assert.That(expansion.Assignments[1].Code).IsNull();
        await Assert.That(expansion.Assignments[2].Code).IsEqualTo(WallsCode);
    }

    [Test]
    public async Task Expand_StoppedAfterFirstUnit_LeavesTailWithoutPairs()
    {
        var wallFirst = Descriptor(1, "type-wall");
        var door = Descriptor(2, "type-door");
        var wallSecond = Descriptor(3, "type-wall");
        ElementDescriptor[] eligible = [wallFirst, door, wallSecond];
        var units = ClassificationUnits.Build(eligible, true);
        ElementCodeAssignment?[] assignments = [Code(wallFirst.ElementId, WallsCode), null];

        var expansion = ClassificationUnits.Expand(eligible, units, assignments, true);

        await Assert.That(expansion.ProcessedUnits).IsEqualTo(1);
        await Assert.That(expansion.ProcessedElements).IsEqualTo(2);
        await Assert.That(expansion.Assignments.Count).IsEqualTo(2);
        await Assert.That(ReferenceEquals(expansion.Assignments[0].Descriptor, wallFirst)).IsTrue();
        await Assert.That(ReferenceEquals(expansion.Assignments[1].Descriptor, wallSecond)).IsTrue();
    }

    [Test]
    public async Task Expand_ShorterAssignments_LeaveTailUnprocessed()
    {
        var wallFirst = Descriptor(1, "type-wall");
        var door = Descriptor(2, "type-door");
        var wallSecond = Descriptor(3, "type-wall");
        ElementDescriptor[] eligible = [wallFirst, door, wallSecond];
        var units = ClassificationUnits.Build(eligible, true);
        ElementCodeAssignment?[] assignments = [Code(wallFirst.ElementId, WallsCode)];

        var expansion = ClassificationUnits.Expand(eligible, units, assignments, true);

        await Assert.That(expansion.ProcessedUnits).IsEqualTo(1);
        await Assert.That(expansion.ProcessedElements).IsEqualTo(2);
        await Assert.That(expansion.Assignments.Count).IsEqualTo(2);
        await Assert.That(ReferenceEquals(expansion.Assignments[0].Descriptor, wallFirst)).IsTrue();
        await Assert.That(ReferenceEquals(expansion.Assignments[1].Descriptor, wallSecond)).IsTrue();
        await Assert.That(expansion.Assignments[0].Code).IsEqualTo(WallsCode);
    }

    [Test]
    public async Task Expand_ByElement_ReturnsPairsInEligibleOrder()
    {
        var first = Descriptor(1, "type-wall");
        var second = Descriptor(2, "type-door");
        var third = Descriptor(3, "type-wall");
        ElementDescriptor[] eligible = [first, second, third];
        var units = ClassificationUnits.Build(eligible, false);
        ElementCodeAssignment?[] assignments =
        [
            Code(first.ElementId, WallsCode),
            Code(second.ElementId, DoorsCode),
            Code(third.ElementId, WallsCode)
        ];

        var expansion = ClassificationUnits.Expand(eligible, units, assignments, false);

        await Assert.That(expansion.ProcessedUnits).IsEqualTo(3);
        await Assert.That(expansion.ProcessedElements).IsEqualTo(3);
        await Assert.That(expansion.Assignments.Count).IsEqualTo(3);

        await Assert.That(ReferenceEquals(expansion.Assignments[0].Descriptor, first)).IsTrue();
        await Assert.That(ReferenceEquals(expansion.Assignments[1].Descriptor, second)).IsTrue();
        await Assert.That(ReferenceEquals(expansion.Assignments[2].Descriptor, third)).IsTrue();
        await Assert.That(expansion.Assignments[0].Code).IsEqualTo(WallsCode);
        await Assert.That(expansion.Assignments[1].Code).IsEqualTo(DoorsCode);
        await Assert.That(expansion.Assignments[2].Code).IsEqualTo(WallsCode);
    }

    [Test]
    public async Task Expand_ByElement_StoppedMidway_LeavesTailWithoutPairs()
    {
        var first = Descriptor(1, "type-wall");
        var second = Descriptor(2, "type-door");
        var third = Descriptor(3, "type-wall");
        ElementDescriptor[] eligible = [first, second, third];
        var units = ClassificationUnits.Build(eligible, false);
        ElementCodeAssignment?[] assignments = [Code(first.ElementId, WallsCode)];

        var expansion = ClassificationUnits.Expand(eligible, units, assignments, false);

        await Assert.That(expansion.ProcessedUnits).IsEqualTo(1);
        await Assert.That(expansion.ProcessedElements).IsEqualTo(1);
        await Assert.That(expansion.Assignments.Count).IsEqualTo(1);
        await Assert.That(ReferenceEquals(expansion.Assignments[0].Descriptor, first)).IsTrue();
    }

    [Test]
    public async Task Expand_EmptyInput_ReturnsEmptyExpansion()
    {
        var expansion = ClassificationUnits.Expand([], [], [], true);

        await Assert.That(expansion.Assignments.Count).IsEqualTo(0);
        await Assert.That(expansion.ProcessedElements).IsEqualTo(0);
        await Assert.That(expansion.ProcessedUnits).IsEqualTo(0);
    }

    private static ElementDescriptor Descriptor(long elementId, string typeId, long typeElementId = 100)
    {
        return new ElementDescriptor(
            elementId,
            typeId,
            "OST_Walls",
            "Стены",
            "Базовая стена",
            $"Стена {elementId}",
            typeElementId: typeElementId);
    }

    private static string ElementKey(ElementDescriptor descriptor)
    {
        return descriptor.ElementId.ToString(CultureInfo.InvariantCulture);
    }

    private static ElementCodeAssignment Code(long elementId, string? code)
    {
        return new ElementCodeAssignment(elementId, code);
    }

    private static IReadOnlyList<(ElementDescriptor Descriptor, string? Code)> Pairs(
        params (ElementDescriptor Descriptor, string? Code)[] pairs)
    {
        return pairs;
    }
}
