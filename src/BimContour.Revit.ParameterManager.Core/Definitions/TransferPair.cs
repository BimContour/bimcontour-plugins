namespace BimContour.Revit.ParameterManager.Core.Definitions;

/// <summary>
///     A source element paired with a target element, addressed by portable element ids.
/// </summary>
public sealed class TransferPair
{
    public TransferPair(long sourceElementId, long targetElementId)
    {
        SourceElementId = sourceElementId;
        TargetElementId = targetElementId;
    }

    public long SourceElementId { get; }

    public long TargetElementId { get; }
}
