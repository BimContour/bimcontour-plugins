namespace BimContour.Revit.ParameterManager.Core.Definitions;

/// <summary>
///     The final outcome of a single source-to-target parameter transfer.
/// </summary>
public enum TransferStatus
{
    /// <summary>The value was written to the target parameter.</summary>
    Applied,

    /// <summary>
    ///     The value was converted (units, separators, storage type) and the converted value was
    ///     written to the target parameter.
    /// </summary>
    Converted,

    /// <summary>The target already held the source value; nothing was written.</summary>
    NoChange,

    /// <summary>The source element lacks the source parameter.</summary>
    SourceMissing,

    /// <summary>The target element lacks the target parameter.</summary>
    TargetMissing,

    /// <summary>The source and target parameter storage types are incompatible.</summary>
    TypeMismatch,

    /// <summary>The target parameter is read-only.</summary>
    ReadOnly,

    /// <summary>The write threw; this pair was skipped.</summary>
    Failed
}
