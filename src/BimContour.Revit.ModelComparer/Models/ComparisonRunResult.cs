using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Models;

/// <summary>
///     The outcome of one comparison run: the report plus the two models it was produced from. The
///     document keys identify the models the rows belong to, so «Выделить в модели» resolves the
///     right document even after the active document has changed; the titles and the link lists are
///     shown on the dashboard and under the run summary.
/// </summary>
public sealed class ComparisonRunResult
{
    /// <summary>Creates the run result.</summary>
    /// <param name="report">The reported differences and the run counters.</param>
    /// <param name="originalDocumentKey">The <c>DocumentIdentity.Key</c> of the old model.</param>
    /// <param name="modifiedDocumentKey">The <c>DocumentIdentity.Key</c> of the new model.</param>
    /// <param name="originalTitle">The title of the old model.</param>
    /// <param name="modifiedTitle">The title of the new model.</param>
    /// <param name="includeLinkedElements">
    ///     Whether the run included the elements of the loaded linked models.
    /// </param>
    /// <param name="originalLinks">
    ///     The links of the old model as the reader found them; <see langword="null" /> and an empty
    ///     list both mean the run did not read links.
    /// </param>
    /// <param name="modifiedLinks">The links of the new model as the reader found them; same as the old model's.</param>
    /// <param name="includeGeometry">
    ///     Whether the run read and compared the geometry of the matched pairs. The dashboard shows the
    ///     geometry block and the geometry chart only when it did.
    /// </param>
    public ComparisonRunResult(
        ComparisonReport report,
        string originalDocumentKey,
        string modifiedDocumentKey,
        string originalTitle,
        string modifiedTitle,
        bool includeLinkedElements = false,
        IReadOnlyList<LinkSnapshotInfo>? originalLinks = null,
        IReadOnlyList<LinkSnapshotInfo>? modifiedLinks = null,
        bool includeGeometry = false)
    {
        Report = report ?? throw new ArgumentNullException(nameof(report));
        OriginalDocumentKey = originalDocumentKey ?? throw new ArgumentNullException(nameof(originalDocumentKey));
        ModifiedDocumentKey = modifiedDocumentKey ?? throw new ArgumentNullException(nameof(modifiedDocumentKey));
        OriginalTitle = originalTitle ?? string.Empty;
        ModifiedTitle = modifiedTitle ?? string.Empty;
        IncludeLinkedElements = includeLinkedElements;
        OriginalLinks = originalLinks ?? Array.Empty<LinkSnapshotInfo>();
        ModifiedLinks = modifiedLinks ?? Array.Empty<LinkSnapshotInfo>();
        IncludeGeometry = includeGeometry;
    }

    /// <summary>The reported differences and the counters of the run.</summary>
    public ComparisonReport Report { get; }

    /// <summary>The <c>DocumentIdentity.Key</c> of the old model.</summary>
    public string OriginalDocumentKey { get; }

    /// <summary>The <c>DocumentIdentity.Key</c> of the new model.</summary>
    public string ModifiedDocumentKey { get; }

    /// <summary>The title of the old model.</summary>
    public string OriginalTitle { get; }

    /// <summary>The title of the new model.</summary>
    public string ModifiedTitle { get; }

    /// <summary>Whether the run included the elements of the loaded linked models.</summary>
    public bool IncludeLinkedElements { get; }

    /// <summary>Whether the run read and compared the geometry of the matched pairs.</summary>
    public bool IncludeGeometry { get; }

    /// <summary>
    ///     The links of the old model: the loaded ones with their element counts and the unloaded ones
    ///     with zero; empty when the run did not include linked elements.
    /// </summary>
    public IReadOnlyList<LinkSnapshotInfo> OriginalLinks { get; }

    /// <summary>
    ///     The links of the new model: the loaded ones with their element counts and the unloaded ones
    ///     with zero; empty when the run did not include linked elements.
    /// </summary>
    public IReadOnlyList<LinkSnapshotInfo> ModifiedLinks { get; }
}
