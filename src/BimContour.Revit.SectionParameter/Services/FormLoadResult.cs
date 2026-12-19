namespace BimContour.Revit.SectionParameter.Services;

/// <summary>
///     The outcome of copying forms from another project file.
/// </summary>
public sealed class FormLoadResult
{
    public FormLoadResult(int copiedCount, int duplicateTypeCount)
    {
        CopiedCount = copiedCount;
        DuplicateTypeCount = duplicateTypeCount;
    }

    /// <summary>How many form elements were copied into the current document.</summary>
    public int CopiedCount { get; }

    /// <summary>
    ///     How many copied types collided with same-named types of the current document. Revit offers
    ///     only merging or aborting here; the copied forms adopted the destination types.
    /// </summary>
    public int DuplicateTypeCount { get; }
}
