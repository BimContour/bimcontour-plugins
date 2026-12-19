namespace BimContour.Revit.DuplicateFinder.Services;

/// <summary>
///     The outcome of a «Удалить выделенные» call: whether the elements were deleted, which ids the
///     document actually removed (including elements deleted as dependents) and the one-line message
///     the status bar shows.
/// </summary>
public sealed class DeletionResult
{
    private DeletionResult(
        bool success,
        string message,
        IReadOnlyList<long> deletedIds,
        int skippedCount)
    {
        Success = success;
        Message = message;
        DeletedIds = deletedIds;
        SkippedCount = skippedCount;
    }

    /// <summary>Whether the deletion transaction was committed.</summary>
    public bool Success { get; }

    /// <summary>The user-facing result message.</summary>
    public string Message { get; }

    /// <summary>The element ids deleted in the document, as reported by Revit.</summary>
    public IReadOnlyList<long> DeletedIds { get; }

    /// <summary>How many requested ids were not found in the document.</summary>
    public int SkippedCount { get; }

    /// <summary>Creates a successful result.</summary>
    public static DeletionResult Succeeded(
        string message,
        IReadOnlyList<long> deletedIds,
        int skippedCount) =>
        new(true, message, deletedIds, skippedCount);

    /// <summary>Creates a failed result.</summary>
    public static DeletionResult Failed(string message) =>
        new(false, message, Array.Empty<long>(), 0);
}
