using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     Turns assignments into a deterministic write plan. Elements are grouped by type: when every
///     element of a group carries the same code and the caller allows in-place overwrite (the
///     type-level classifier does), the code goes to the type without a duplicate; otherwise each
///     assigned code needs a duplicate of the type. The stub code «999» always overwrites in place.
///     An element without a code is never covered by a type write and stays untouched.
/// </summary>
public static class WritePlanner
{
    /// <summary>
    ///     Builds the plan; elements without a code become <see cref="WriteStatus.NoAssignment" /> rows.
    ///     Codes are trimmed before comparison and before they enter the plan.
    /// </summary>
    /// <param name="overwriteExistingTypeCodes">
    ///     When <see langword="true" />, a type whose current code differs from the single assigned
    ///     code gets the code written in place instead of a duplicate. The caller sets it when the
    ///     plan covers every instance of the type (the type-level classifier does), so no element is
    ///     left on the old type.
    /// </param>
    public static WritePlan Build(
        IReadOnlyList<(ElementDescriptor Descriptor, string? Code)> pairs,
        bool overwriteExistingTypeCodes = false)
    {
        if (pairs is null) throw new ArgumentNullException(nameof(pairs));
        if (pairs.Count == 0)
        {
            return new WritePlan(
                Array.Empty<WritePlanRow>(),
                Array.Empty<TypeWrite>(),
                Array.Empty<TypeDuplicate>());
        }

        var groups = BuildGroups(pairs, out var byTypeId);
        var typeWrites = new List<TypeWrite>();
        var typeDuplicates = new List<TypeDuplicate>();

        foreach (var group in groups)
            CollectWrites(group, typeWrites, typeDuplicates, overwriteExistingTypeCodes);

        var rows = BuildRows(pairs, byTypeId);
        return new WritePlan(rows, typeWrites, typeDuplicates);
    }

    private static List<Group> BuildGroups(
        IReadOnlyList<(ElementDescriptor Descriptor, string? Code)> pairs,
        out Dictionary<string, Group> byTypeId)
    {
        var groups = new List<Group>();
        byTypeId = new Dictionary<string, Group>(StringComparer.Ordinal);

        foreach (var pair in pairs)
        {
            var descriptor = pair.Descriptor;
            if (descriptor is null)
                throw new ArgumentException("The descriptor of a pair is null", nameof(pairs));

            if (!byTypeId.TryGetValue(descriptor.TypeId, out var group))
            {
                group = new Group(descriptor);
                byTypeId.Add(descriptor.TypeId, group);
                groups.Add(group);
            }

            group.Items.Add((descriptor, NormalizeCode(pair.Code)));
        }

        return groups;
    }

    private static List<WritePlanRow> BuildRows(
        IReadOnlyList<(ElementDescriptor Descriptor, string? Code)> pairs,
        Dictionary<string, Group> byTypeId)
    {
        var rows = new List<WritePlanRow>(pairs.Count);

        foreach (var pair in pairs)
        {
            var descriptor = pair.Descriptor;
            var group = byTypeId[descriptor.TypeId];
            var code = NormalizeCode(pair.Code);

            rows.Add(new WritePlanRow(
                descriptor.ElementId,
                descriptor.TypeId,
                group.CurrentCode,
                code,
                ResolveStatus(group, code)));
        }

        return rows;
    }

    private static void CollectWrites(
        Group group,
        List<TypeWrite> typeWrites,
        List<TypeDuplicate> typeDuplicates,
        bool overwriteExistingTypeCodes)
    {
        var codeGroups = CollectCodeGroups(group);
        group.DistinctCodeCount = codeGroups.Count;
        group.AllElementsCoded = codeGroups.Sum(codeGroup => codeGroup.ElementIds.Count) == group.Items.Count;

        if (codeGroups.Count == 0) return;

        // One code for every element of the type. When the caller guarantees that the plan covers
        // the whole type (the type-level classifier does) and the overwrite policy is on, write it
        // in place: a duplicate would leave an unused type and force a ChangeTypeId per instance,
        // which regenerates the model and takes minutes on a large plan. The stub («999») always
        // overwrites — it marks the type as out of scope.
        var isSingleCode = codeGroups.Count == 1 && group.AllElementsCoded;
        var overwrite = isSingleCode
                        && (overwriteExistingTypeCodes || codeGroups[0].Code == StubCodePlanner.DefaultCode);

        if (overwrite)
        {
            group.IsTypeOverwrite = true;
            if (group.CurrentCode != codeGroups[0].Code)
                typeWrites.Add(new TypeWrite(group.TypeId, codeGroups[0].Code, group.TypeElementId));

            return;
        }

        if (group.CurrentCode is not null)
        {
            foreach (var codeGroup in codeGroups)
            {
                if (codeGroup.Code == group.CurrentCode) continue;

                typeDuplicates.Add(new TypeDuplicate(
                    group.TypeId, group.BaseTypeName, codeGroup.Code, codeGroup.ElementIds,
                    group.TypeElementId));
            }

            return;
        }

        // A type write covers every element of the type, so it is only safe when no element of the
        // group is left without a code. Otherwise the coded elements need their own duplicate.
        if (codeGroups.Count == 1 && group.AllElementsCoded)
        {
            typeWrites.Add(new TypeWrite(group.TypeId, codeGroups[0].Code, group.TypeElementId));
            return;
        }

        foreach (var codeGroup in codeGroups)
        {
            typeDuplicates.Add(new TypeDuplicate(
                group.TypeId, group.BaseTypeName, codeGroup.Code, codeGroup.ElementIds,
                group.TypeElementId));
        }
    }

    private static List<CodeGroup> CollectCodeGroups(Group group)
    {
        var codeGroups = new List<CodeGroup>();
        var byCode = new Dictionary<string, CodeGroup>(StringComparer.Ordinal);

        foreach (var item in group.Items)
        {
            var code = item.Code;
            if (code is null) continue;

            if (!byCode.TryGetValue(code, out var codeGroup))
            {
                codeGroup = new CodeGroup(code);
                byCode.Add(code, codeGroup);
                codeGroups.Add(codeGroup);
            }

            codeGroup.ElementIds.Add(item.Descriptor.ElementId);
        }

        return codeGroups;
    }

    private static WriteStatus ResolveStatus(Group group, string? code)
    {
        if (code is null) return WriteStatus.NoAssignment;

        if (group.IsTypeOverwrite)
            return group.CurrentCode == code
                ? WriteStatus.Unchanged
                : WriteStatus.WrittenToType;

        if (group.CurrentCode is not null)
            return code == group.CurrentCode ? WriteStatus.Unchanged : WriteStatus.DuplicatedType;

        return group.DistinctCodeCount == 1 && group.AllElementsCoded
            ? WriteStatus.WrittenToType
            : WriteStatus.DuplicatedType;
    }

    private static string? NormalizeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;

        // A code pasted into the model may carry invisible Unicode format characters (a
        // zero-width space and its relatives): the string compares different from the same
        // visible code and the planner would build a pointless type duplicate. Strip them
        // before any comparison and before the value enters the plan.
        var builder = new StringBuilder(code!.Length);
        foreach (var character in code.Trim())
        {
            if (char.GetUnicodeCategory(character) != UnicodeCategory.Format)
                builder.Append(character);
        }

        var normalized = builder.ToString();
        return normalized.Length == 0 ? null : normalized;
    }

    private sealed class Group
    {
        public Group(ElementDescriptor first)
        {
            TypeId = first.TypeId;
            TypeElementId = first.TypeElementId;
            CurrentCode = NormalizeCode(first.CurrentTypeCode);
            BaseTypeName = first.TypeName;
        }

        public string TypeId { get; }

        public long TypeElementId { get; }

        public string? CurrentCode { get; }

        public string BaseTypeName { get; }

        public List<(ElementDescriptor Descriptor, string? Code)> Items { get; } = new();

        public int DistinctCodeCount { get; set; }

        /// <summary>Whether every element of the group received a code, so a type write covers them all.</summary>
        public bool AllElementsCoded { get; set; }

        /// <summary>Whether the group's single code is written over the current type code.</summary>
        public bool IsTypeOverwrite { get; set; }
    }

    private sealed class CodeGroup
    {
        public CodeGroup(string code)
        {
            Code = code;
        }

        public string Code { get; }

        public List<long> ElementIds { get; } = new();
    }
}
