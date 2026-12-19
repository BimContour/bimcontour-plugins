namespace BimContour.Revit.ModelComparer.Models;

/// <summary>
///     One linked model of a compared document as the snapshot reader found it: the identity of the
///     link between model versions, the display name, whether its elements were read and how many of
///     them went into the comparison. An unloaded link carries zero elements, so the run summary shows
///     what was skipped instead of failing the run; a loaded link whose read failed also carries zero
///     elements and stays loaded.
/// </summary>
public sealed class LinkSnapshotInfo
{
    /// <summary>Creates the entry of one linked model.</summary>
    /// <param name="sourceKey">
    ///     The identity of the link between model versions: the link type name trimmed and upper-cased,
    ///     so that the elements of the same link pair between the two models.
    /// </param>
    /// <param name="name">The name of the link as the model shows it; trimmed.</param>
    /// <param name="isLoaded">Whether the linked document was read.</param>
    /// <param name="elementCount">
    ///     The number of elements read from the linked document; zero for an unloaded link.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="elementCount" /> is negative.</exception>
    public LinkSnapshotInfo(string sourceKey, string name, bool isLoaded, int elementCount)
    {
        if (elementCount < 0)
            throw new ArgumentOutOfRangeException(
                nameof(elementCount),
                elementCount,
                "The element count must not be negative.");

        Name = name?.Trim() ?? string.Empty;
        SourceKey = sourceKey?.Trim() ?? string.Empty;
        IsLoaded = isLoaded;
        ElementCount = elementCount;
    }

    /// <summary>
    ///     The identity of the link between model versions: the link type name trimmed and upper-cased.
    ///     A renamed link gets a new identity, so its elements are reported as removed and added
    ///     instead of being paired.
    /// </summary>
    public string SourceKey { get; }

    /// <summary>The link name for display; trimmed.</summary>
    public string Name { get; }

    /// <summary>
    ///     Whether the link is loaded. A loaded link whose read failed also reports
    ///     <see langword="true" />, with <see cref="ElementCount" /> zero.
    /// </summary>
    public bool IsLoaded { get; }

    /// <summary>The number of elements read from the linked document; zero for an unloaded link.</summary>
    public int ElementCount { get; }
}
