using System;
using System.Collections.Generic;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     Builds the write plan that marks the element types of the excluded categories with the stub
///     code («999»). Unlike <see cref="WritePlanner" /> the stub always overwrites the current type
///     code and never creates type duplicates: the excluded categories are auxiliary by definition,
///     so a duplicate type per code would only pollute the model. An element without a resolvable
///     type (a sheet, for example) is left untouched and planned as
///     <see cref="WriteStatus.NoAssignment" />.
/// </summary>
public static class StubCodePlanner
{
    /// <summary>The code that marks an element as «не классифицировано».</summary>
    public const string DefaultCode = "999";

    /// <summary>
    ///     Builds the plan: one row per element and one type write per distinct type whose current
    ///     code differs from the stub, in first-appearance order.
    /// </summary>
    public static WritePlan Build(IReadOnlyList<StubCodeTarget> targets, string stubCode = DefaultCode)
    {
        if (targets is null) throw new ArgumentNullException(nameof(targets));
        if (string.IsNullOrWhiteSpace(stubCode))
            throw new ArgumentException("The stub code is empty", nameof(stubCode));

        var code = stubCode.Trim();
        var rows = new List<WritePlanRow>(targets.Count);
        var typeWrites = new List<TypeWrite>();
        var writtenTypes = new HashSet<string>(StringComparer.Ordinal);

        foreach (var target in targets)
        {
            var status = ResolveStatus(target, code);
            rows.Add(new WritePlanRow(target.ElementId, target.TypeId, target.CurrentCode, code, status));

            // The type carries the code, so one write covers every element of that type.
            if (status == WriteStatus.WrittenToType && writtenTypes.Add(target.TypeId))
                typeWrites.Add(new TypeWrite(target.TypeId, code, target.TypeElementId));
        }

        return new WritePlan(rows, typeWrites, Array.Empty<TypeDuplicate>());
    }

    private static WriteStatus ResolveStatus(StubCodeTarget target, string stubCode)
    {
        if (target.TypeElementId <= 0) return WriteStatus.NoAssignment;

        return string.Equals(target.CurrentCode?.Trim(), stubCode, StringComparison.Ordinal)
            ? WriteStatus.Unchanged
            : WriteStatus.WrittenToType;
    }
}
