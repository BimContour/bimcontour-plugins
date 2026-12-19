using System;

namespace BimContour.Revit.ModelComparer.Core.Comparison;

/// <summary>
///     A pair of the same element in both model versions, matched by the source-scoped
///     <see cref="ElementSnapshot.UniqueId" /> (the source identity and the unique id).
///     The pairs cover every matched element, not only the reported differences: the parameters tab
///     compares the required parameters of a code on the pairs whose code matched.
/// </summary>
public sealed class MatchedElementPair
{
    /// <summary>Creates a matched pair.</summary>
    /// <param name="original">The element in the old model.</param>
    /// <param name="modified">The element in the new model.</param>
    /// <exception cref="ArgumentNullException">A side is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">The sides belong to different sources.</exception>
    public MatchedElementPair(ElementSnapshot original, ElementSnapshot modified)
    {
        Original = original ?? throw new ArgumentNullException(nameof(original));
        Modified = modified ?? throw new ArgumentNullException(nameof(modified));

        if (!string.Equals(original.SourceKey, modified.SourceKey, StringComparison.Ordinal))
            throw new ArgumentException("Both sides of a pair must belong to the same source.", nameof(original));
    }

    /// <summary>The element in the old model.</summary>
    public ElementSnapshot Original { get; }

    /// <summary>The element in the new model.</summary>
    public ElementSnapshot Modified { get; }

    /// <summary>The unique id both sides share; taken from the old model.</summary>
    public string UniqueId => Original.UniqueId;

    /// <summary>The id in the old model.</summary>
    public long OriginalElementId => Original.ElementId;

    /// <summary>The id in the new model.</summary>
    public long ModifiedElementId => Modified.ElementId;

    /// <summary>The classification code in the old model; empty when the code is not filled.</summary>
    public string OriginalCode => Original.ClassificationCode;

    /// <summary>The classification code in the new model; empty when the code is not filled.</summary>
    public string ModifiedCode => Modified.ClassificationCode;

    /// <summary>
    ///     Whether both codes are filled and equal: the pair's required parameters may be compared.
    ///     Equality is ordinal and ignores case.
    /// </summary>
    public bool CodeMatched =>
        OriginalCode.Length > 0
        && ModifiedCode.Length > 0
        && string.Equals(OriginalCode, ModifiedCode, StringComparison.OrdinalIgnoreCase);

    /// <summary>The code of the pair: the new model's code.</summary>
    public string Code => ModifiedCode;

    /// <summary>The source identity of the pair; empty when the element belongs to the compared model itself.</summary>
    public string SourceKey => Original.SourceKey;

    /// <summary>The source display name; empty when the element belongs to the compared model itself.</summary>
    public string SourceName => Original.SourceName;

    /// <summary>Whether the pair comes from a loaded linked model rather than the compared model.</summary>
    public bool IsFromLink => Original.IsFromLink;

    /// <inheritdoc />
    public override string ToString() => $"{UniqueId}: {OriginalCode} -> {ModifiedCode}";
}
