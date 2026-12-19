using System;
using System.Collections.Generic;
using System.Globalization;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     Turns the eligible descriptors into the units the AI classifies and expands the returned codes
///     back onto the elements. The code column is a type parameter, so the default unit is an element
///     type: sending one representative per type instead of every instance cuts the request size by the
///     instance-per-type ratio and keeps the whole type consistent. Per-element mode keeps the old
///     one-unit-per-element behaviour for types that must receive different codes on different
///     instances. The expansion returns pairs in the collected order, so the preview stays ordered like
///     the selection table even though the units are grouped.
/// </summary>
public static class ClassificationUnits
{
    /// <summary>
    ///     Builds the classification units of a run. Type units appear in the order their type is met
    ///     first, and each unit's elements keep the collected order. A descriptor with no type id
    ///     cannot be grouped safely, so it becomes its own unit even in type-level mode.
    /// </summary>
    public static IReadOnlyList<ClassificationUnit> Build(
        IReadOnlyList<ElementDescriptor> eligible,
        bool byType)
    {
        if (eligible is null) throw new ArgumentNullException(nameof(eligible));
        if (eligible.Count == 0) return Array.Empty<ClassificationUnit>();

        return byType ? BuildTypeUnits(eligible) : BuildElementUnits(eligible);
    }

    private static IReadOnlyList<ClassificationUnit> BuildElementUnits(IReadOnlyList<ElementDescriptor> eligible)
    {
        var units = new List<ClassificationUnit>(eligible.Count);

        foreach (var descriptor in eligible)
            units.Add(new ClassificationUnit(KeyOf(descriptor, false), descriptor, new[] { descriptor }));

        return units;
    }

    private static IReadOnlyList<ClassificationUnit> BuildTypeUnits(IReadOnlyList<ElementDescriptor> eligible)
    {
        var order = new List<string>();
        var grouped = new Dictionary<string, List<ElementDescriptor>>(StringComparer.Ordinal);

        foreach (var descriptor in eligible)
        {
            var key = KeyOf(descriptor, true);
            if (!grouped.TryGetValue(key, out var elements))
            {
                elements = new List<ElementDescriptor>();
                grouped.Add(key, elements);
                order.Add(key);
            }

            elements.Add(descriptor);
        }

        var units = new List<ClassificationUnit>(order.Count);
        foreach (var key in order)
        {
            var elements = grouped[key];
            units.Add(new ClassificationUnit(key, elements[0], elements));
        }

        return units;
    }

    /// <summary>
    ///     Expands the per-unit outcome back onto the elements. A <see langword="null" /> entry (a batch
    ///     that never finished, so a stopped run) leaves its unit's elements out of the result; a
    ///     finished unit whose <c>Code</c> is <see langword="null" /> still yields its elements with
    ///     <c>Code = null</c>, because the AI saw them and assigned nothing.
    /// </summary>
    public static ClassificationExpansion Expand(
        IReadOnlyList<ElementDescriptor> eligible,
        IReadOnlyList<ClassificationUnit> units,
        IReadOnlyList<ElementCodeAssignment?> assignments,
        bool byType)
    {
        if (eligible is null) throw new ArgumentNullException(nameof(eligible));
        if (units is null) throw new ArgumentNullException(nameof(units));
        if (assignments is null) throw new ArgumentNullException(nameof(assignments));

        var processedCodes = new Dictionary<string, string?>(StringComparer.Ordinal);
        var processedUnits = 0;
        var count = Math.Min(units.Count, assignments.Count);

        for (var index = 0; index < count; index++)
        {
            var assignment = assignments[index];
            if (assignment is null) continue;

            processedCodes[units[index].Key] = assignment.Code;
            processedUnits++;
        }

        var pairs = new List<(ElementDescriptor Descriptor, string? Code)>(eligible.Count);
        var processedElements = 0;

        foreach (var descriptor in eligible)
        {
            if (!processedCodes.TryGetValue(KeyOf(descriptor, byType), out var code)) continue;

            pairs.Add((descriptor, code));
            processedElements++;
        }

        return new ClassificationExpansion(pairs, processedElements, processedUnits);
    }

    /// <summary>
    ///     The grouping key of a descriptor. The element id is the fallback when no type id is known:
    ///     grouping such elements by their empty type id would merge unrelated types into one unit.
    /// </summary>
    private static string KeyOf(ElementDescriptor descriptor, bool byType)
    {
        if (byType && !string.IsNullOrEmpty(descriptor.TypeId)) return descriptor.TypeId;

        return descriptor.ElementId.ToString(CultureInfo.InvariantCulture);
    }
}
