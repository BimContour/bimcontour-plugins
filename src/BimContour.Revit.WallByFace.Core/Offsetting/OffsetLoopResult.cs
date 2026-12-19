namespace BimContour.Revit.WallByFace.Core.Offsetting;

/// <summary>
///     The result of offsetting one contour: the offset contour, or the user-facing reason it could not
///     be built (the offset is too large, the joint cannot be resolved, and so on).
/// </summary>
public sealed class OffsetLoopResult
{
    private OffsetLoopResult(OffsetLoop? loop, string? failureMessage, long? failureWallId)
    {
        Loop = loop;
        FailureMessage = failureMessage;
        FailureWallId = failureWallId;
    }

    /// <summary>True when the offset contour was built.</summary>
    public bool IsSuccess => Loop is not null;

    /// <summary>The offset contour; <see langword="null" /> when the offset failed.</summary>
    public OffsetLoop? Loop { get; }

    /// <summary>The user-facing failure reason; <see langword="null" /> on success.</summary>
    public string? FailureMessage { get; }

    /// <summary>The wall the failure belongs to, when it is known.</summary>
    public long? FailureWallId { get; }

    /// <summary>Creates a successful result.</summary>
    public static OffsetLoopResult Success(OffsetLoop loop) =>
        new(loop ?? throw new System.ArgumentNullException(nameof(loop)), null, null);

    /// <summary>Creates a failed result.</summary>
    /// <param name="message">The user-facing failure reason.</param>
    /// <param name="wallId">The wall the failure belongs to, when it is known.</param>
    public static OffsetLoopResult Failure(string message, long? wallId = null) =>
        new(null, message, wallId);
}
