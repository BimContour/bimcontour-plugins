using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>What the apply step will do with one element.</summary>
public enum WriteStatus
{
    /// <summary>The type already carries the assigned code.</summary>
    Unchanged,

    /// <summary>The assignment is written to the element's type.</summary>
    WrittenToType,

    /// <summary>The type gets a duplicate because its current code differs from the assignment.</summary>
    DuplicatedType,

    /// <summary>
    ///     The element received no code and is left untouched. Uncoded elements of a type group also
    ///     prevent a type write: coded elements of that group are moved to a type duplicate instead.
    /// </summary>
    NoAssignment,

    /// <summary>The Revit layer could not write the element.</summary>
    Failed
}

/// <summary>One element of the write plan, in the order the elements were submitted.</summary>
public sealed class WritePlanRow
{
    public WritePlanRow(long elementId, string typeId, string? currentCode, string? newCode, WriteStatus status)
    {
        ElementId = elementId;
        TypeId = typeId ?? throw new ArgumentNullException(nameof(typeId));
        CurrentCode = currentCode;
        NewCode = newCode;
        Status = status;
    }

    /// <summary>The element id inside the document.</summary>
    public long ElementId { get; }

    /// <summary>The stable string id of the element type.</summary>
    public string TypeId { get; }

    /// <summary>The code currently set on the type, or <see langword="null" /> when the type has none.</summary>
    public string? CurrentCode { get; }

    /// <summary>The assigned code, or <see langword="null" /> when the element received none.</summary>
    public string? NewCode { get; }

    /// <summary>The intended outcome for the element.</summary>
    public WriteStatus Status { get; }
}

/// <summary>A code written to an existing type in place: an empty type parameter or the stub code «999».</summary>
public sealed class TypeWrite
{
    public TypeWrite(string typeId, string code, long typeElementId)
    {
        TypeId = typeId ?? throw new ArgumentNullException(nameof(typeId));
        Code = code ?? throw new ArgumentNullException(nameof(code));
        TypeElementId = typeElementId;
    }

    /// <summary>The stable string id of the type to write.</summary>
    public string TypeId { get; }

    /// <summary>The element id of the type the code is written to.</summary>
    public long TypeElementId { get; }

    /// <summary>The code to write into the type parameter.</summary>
    public string Code { get; }
}

/// <summary>
///     A type that duplicates because its current code is empty and the assignments diverge, or
///     because it already carries another code.
/// </summary>
public sealed class TypeDuplicate
{
    public TypeDuplicate(
        string typeId,
        string baseTypeName,
        string code,
        IReadOnlyList<long> elementIds,
        long typeElementId)
    {
        TypeId = typeId ?? throw new ArgumentNullException(nameof(typeId));
        BaseTypeName = baseTypeName ?? throw new ArgumentNullException(nameof(baseTypeName));
        Code = code ?? throw new ArgumentNullException(nameof(code));
        ElementIds = elementIds ?? throw new ArgumentNullException(nameof(elementIds));
        TypeElementId = typeElementId;
    }

    /// <summary>The stable string id of the type to duplicate.</summary>
    public string TypeId { get; }

    /// <summary>The element id of the type to duplicate.</summary>
    public long TypeElementId { get; }

    /// <summary>The name of the type being duplicated.</summary>
    public string BaseTypeName { get; }

    /// <summary>The code the duplicate carries.</summary>
    public string Code { get; }

    /// <summary>The elements reassigned to the duplicate, in submission order.</summary>
    public IReadOnlyList<long> ElementIds { get; }
}

/// <summary>The deterministic plan of type writes, type duplicates and per-element outcomes.</summary>
public sealed class WritePlan
{
    public WritePlan(
        IReadOnlyList<WritePlanRow> rows,
        IReadOnlyList<TypeWrite> typeWrites,
        IReadOnlyList<TypeDuplicate> typeDuplicates)
    {
        Rows = rows ?? throw new ArgumentNullException(nameof(rows));
        TypeWrites = typeWrites ?? throw new ArgumentNullException(nameof(typeWrites));
        TypeDuplicates = typeDuplicates ?? throw new ArgumentNullException(nameof(typeDuplicates));
    }

    /// <summary>One row per submitted element, in submission order.</summary>
    public IReadOnlyList<WritePlanRow> Rows { get; }

    /// <summary>Codes written to existing types, grouped by type in first-appearance order.</summary>
    public IReadOnlyList<TypeWrite> TypeWrites { get; }

    /// <summary>Type duplicates, grouped by type and code in first-appearance order.</summary>
    public IReadOnlyList<TypeDuplicate> TypeDuplicates { get; }
}

/// <summary>The counters shown after the write plan is applied.</summary>
public sealed class AssignApplySummary
{
    private AssignApplySummary(
        int appliedCount,
        int writtenToTypeCount,
        int duplicatedTypeCount,
        int unchangedCount,
        int noAssignmentCount,
        int failedCount,
        int typesWritten,
        int typesDuplicated,
        int elements)
    {
        AppliedCount = appliedCount;
        WrittenToTypeCount = writtenToTypeCount;
        DuplicatedTypeCount = duplicatedTypeCount;
        UnchangedCount = unchangedCount;
        NoAssignmentCount = noAssignmentCount;
        FailedCount = failedCount;
        TypesWritten = typesWritten;
        TypesDuplicated = typesDuplicated;
        Elements = elements;
    }

    /// <summary>
    ///     How many elements received a code, either written to the type or to a duplicated type.
    /// </summary>
    public int AppliedCount { get; }

    /// <summary>How many elements received the code on their existing type.</summary>
    public int WrittenToTypeCount { get; }

    /// <summary>How many elements were reassigned to a duplicate type.</summary>
    public int DuplicatedTypeCount { get; }

    /// <summary>How many elements already carried the assigned code.</summary>
    public int UnchangedCount { get; }

    /// <summary>How many elements received no code.</summary>
    public int NoAssignmentCount { get; }

    /// <summary>How many elements the Revit layer failed to write.</summary>
    public int FailedCount { get; }

    /// <summary>How many types receive the code directly.</summary>
    public int TypesWritten { get; }

    /// <summary>How many type duplicates the plan contains.</summary>
    public int TypesDuplicated { get; }

    /// <summary>How many elements the plan covers, one per row.</summary>
    public int Elements { get; }

    /// <summary>Counts the rows, writes and duplicates of the plan.</summary>
    public static AssignApplySummary From(WritePlan plan)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));

        var writtenToType = plan.Rows.Count(row => row.Status == WriteStatus.WrittenToType);
        var duplicatedType = plan.Rows.Count(row => row.Status == WriteStatus.DuplicatedType);
        var unchanged = plan.Rows.Count(row => row.Status == WriteStatus.Unchanged);
        var noAssignment = plan.Rows.Count(row => row.Status == WriteStatus.NoAssignment);
        var failed = plan.Rows.Count(row => row.Status == WriteStatus.Failed);

        return new AssignApplySummary(
            writtenToType + duplicatedType,
            writtenToType,
            duplicatedType,
            unchanged,
            noAssignment,
            failed,
            plan.TypeWrites.Count,
            plan.TypeDuplicates.Count,
            plan.Rows.Count);
    }
}
