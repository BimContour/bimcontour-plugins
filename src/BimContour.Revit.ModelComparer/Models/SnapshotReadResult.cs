using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Models;

/// <summary>
///     The snapshot of one compared document: its own elements, the elements of its loaded directly
///     linked models (when the run includes them) and the links that were found — loaded and unloaded —
///     in the order they were walked. The shared element list feeds the Core comparator; the link list
///     feeds the run summary and shows which links were skipped.
/// </summary>
public sealed class SnapshotReadResult
{
    /// <summary>Creates the snapshot of one document.</summary>
    /// <param name="elements">
    ///     Every compared element: the document's own elements and, when the run includes linked
    ///     elements, the elements of its loaded links. Elements of a link carry the link identity in
    ///     <see cref="ElementSnapshot.SourceKey" />.
    /// </param>
    /// <param name="links">Every direct link of the document, loaded and unloaded, in the walk order.</param>
    /// <exception cref="ArgumentNullException">A collection is <see langword="null" />.</exception>
    public SnapshotReadResult(
        IReadOnlyList<ElementSnapshot> elements,
        IReadOnlyList<LinkSnapshotInfo> links)
    {
        Elements = elements ?? throw new ArgumentNullException(nameof(elements));
        Links = links ?? throw new ArgumentNullException(nameof(links));
    }

    /// <summary>Every compared element of the document, including the elements of its loaded links.</summary>
    public IReadOnlyList<ElementSnapshot> Elements { get; }

    /// <summary>
    ///     Every direct link of the document: the loaded links with the number of their read elements
    ///     and the unloaded ones with zero.
    /// </summary>
    public IReadOnlyList<LinkSnapshotInfo> Links { get; }
}
