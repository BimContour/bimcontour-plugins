using System.Collections.Generic;

namespace BimContour.Revit.DuplicateFinder.Core.Deletion;

/// <summary>
///     The decision of <see cref="DuplicateDeletionPlanner" /> for the rows selected in the results
///     table: which element ids may be deleted in the model and what selected rows are kept or
///     skipped.
/// </summary>
public sealed class DuplicateDeletionPlan
{
    /// <summary>Creates a deletion plan.</summary>
    /// <param name="deleteIds">The element ids to delete, in the selection order.</param>
    /// <param name="skippedPrimaryCount">
    ///     Selected primary members kept because every member of their group was selected.
    /// </param>
    /// <param name="skippedUnreadableCount">Selected non-primary ids that are not positive (R22/R23 ids).</param>
    /// <param name="skippedUnknownCount">Selected ids that do not belong to any current duplicate group.</param>
    public DuplicateDeletionPlan(
        IReadOnlyList<long> deleteIds,
        int skippedPrimaryCount,
        int skippedUnreadableCount,
        int skippedUnknownCount)
    {
        DeleteIds = deleteIds;
        SkippedPrimaryCount = skippedPrimaryCount;
        SkippedUnreadableCount = skippedUnreadableCount;
        SkippedUnknownCount = skippedUnknownCount;
    }

    /// <summary>The element ids to delete, in the selection order.</summary>
    public IReadOnlyList<long> DeleteIds { get; }

    /// <summary>How many elements the plan deletes.</summary>
    public int DeleteCount => DeleteIds.Count;

    /// <summary>Selected primary members kept because their whole group was selected.</summary>
    public int SkippedPrimaryCount { get; }

    /// <summary>Selected non-primary ids that cannot be addressed in the running Revit version.</summary>
    public int SkippedUnreadableCount { get; }

    /// <summary>Selected ids that do not belong to any current duplicate group.</summary>
    public int SkippedUnknownCount { get; }

    /// <summary>Whether the plan has anything to delete.</summary>
    public bool HasActions => DeleteIds.Count > 0;
}
