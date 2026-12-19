using System;

namespace BimContour.Revit.ModelComparer.Core.Comparison;

/// <summary>
///     One reported difference: an element that exists in only one model, or a matched element pair
///     whose classification code differs, or a matched pair whose geometry changed. The display
///     fields come from the side that exists; for a matched pair they come from the new model.
/// </summary>
public sealed class ComparisonRow
{
    /// <summary>Creates a reported difference.</summary>
    /// <param name="kind">Why the element is reported.</param>
    /// <param name="original">The element in the old model; <see langword="null" /> for <see cref="ComparisonRowKind.OnlyInModified" />.</param>
    /// <param name="modified">The element in the new model; <see langword="null" /> for <see cref="ComparisonRowKind.OnlyInOriginal" />.</param>
    /// <param name="geometryState">
    ///     How the geometry of the pair compares. A <see cref="ComparisonRowKind.GeometryChanged" />
    ///     row carries <see cref="GeometryState.Changed" />; a row of another kind leaves the state
    ///     <see cref="GeometryState.NotCompared" />, because a changed geometry of the same pair has a
    ///     row of its own.
    /// </param>
    /// <exception cref="ArgumentNullException">Both snapshots are <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">The snapshots do not match the row kind.</exception>
    public ComparisonRow(
        ComparisonRowKind kind,
        ElementSnapshot? original,
        ElementSnapshot? modified,
        GeometryState geometryState = GeometryState.NotCompared)
    {
        if (original is null && modified is null)
            throw new ArgumentNullException(nameof(original), "A comparison row needs at least one side.");

        var kindRequiresPair = kind is ComparisonRowKind.CodeChanged
            or ComparisonRowKind.CodeAdded
            or ComparisonRowKind.CodeLost
            or ComparisonRowKind.GeometryChanged;
        if (kindRequiresPair && (original is null || modified is null))
            throw new ArgumentException("A matched-pair row needs both sides.", nameof(kind));
        if (kind == ComparisonRowKind.OnlyInOriginal && modified is not null)
            throw new ArgumentException("An old-only row must not carry the new side.", nameof(kind));
        if (kind == ComparisonRowKind.OnlyInModified && original is not null)
            throw new ArgumentException("A new-only row must not carry the old side.", nameof(kind));
        if (original is not null
            && modified is not null
            && !string.Equals(original.SourceKey, modified.SourceKey, StringComparison.Ordinal))
            throw new ArgumentException("Both sides of a pair must belong to the same source.", nameof(original));
        if (kind == ComparisonRowKind.GeometryChanged && geometryState != GeometryState.Changed)
            throw new ArgumentException("A geometry row must carry the changed geometry state.", nameof(geometryState));

        Kind = kind;
        Original = original;
        Modified = modified;
        GeometryState = geometryState;
    }

    /// <summary>Why the element is reported.</summary>
    public ComparisonRowKind Kind { get; }

    /// <summary>The element in the old model; <see langword="null" /> when it was added.</summary>
    public ElementSnapshot? Original { get; }

    /// <summary>The element in the new model; <see langword="null" /> when it was removed.</summary>
    public ElementSnapshot? Modified { get; }

    /// <summary>
    ///     How the geometry of the pair compares; <see cref="GeometryState.NotCompared" /> for an
    ///     element that exists in one model only and for a row of another kind. A pair with both a
    ///     changed code and a changed geometry is reported twice, so its geometry row carries
    ///     <see cref="GeometryState.Changed" /> while its code row does not.
    /// </summary>
    public GeometryState GeometryState { get; }

    /// <summary>Whether the row reports a geometry difference.</summary>
    public bool IsGeometryChanged => Kind == ComparisonRowKind.GeometryChanged;

    /// <summary>The geometry fingerprint of the old side; <see langword="null" /> when absent or unread.</summary>
    public ElementGeometry? OriginalGeometry => Original?.Geometry;

    /// <summary>The geometry fingerprint of the new side; <see langword="null" /> when absent or unread.</summary>
    public ElementGeometry? ModifiedGeometry => Modified?.Geometry;

    /// <summary>The unique id both sides share (or the only existing side's id).</summary>
    public string UniqueId => Modified?.UniqueId ?? Original!.UniqueId;

    /// <summary>The id in the old model; <see langword="null" /> when the element was added.</summary>
    public long? OriginalElementId => Original?.ElementId;

    /// <summary>The id in the new model; <see langword="null" /> when the element was removed.</summary>
    public long? ModifiedElementId => Modified?.ElementId;

    /// <summary>The category name; taken from the new side for a matched pair.</summary>
    public string CategoryName => Modified?.CategoryName ?? Original!.CategoryName;

    /// <summary>The family name; taken from the new side for a matched pair.</summary>
    public string FamilyName => Modified?.FamilyName ?? Original!.FamilyName;

    /// <summary>The type name; taken from the new side for a matched pair.</summary>
    public string TypeName => Modified?.TypeName ?? Original!.TypeName;

    /// <summary>The element name; taken from the new side for a matched pair.</summary>
    public string Name => Modified?.Name ?? Original!.Name;

    /// <summary>The level name; taken from the new side for a matched pair.</summary>
    public string LevelName => Modified?.LevelName ?? Original!.LevelName;

    /// <summary>The source identity of the element; empty when it belongs to the compared model itself.</summary>
    public string SourceKey => Modified?.SourceKey ?? Original!.SourceKey;

    /// <summary>The source display name; empty when the element belongs to the compared model itself.</summary>
    public string SourceName => Modified?.SourceName ?? Original!.SourceName;

    /// <summary>Whether the element comes from a loaded linked model rather than the compared model.</summary>
    public bool IsFromLink => Modified?.IsFromLink ?? Original!.IsFromLink;

    /// <summary>The code in the old model; empty when the element was added or the code is not filled.</summary>
    public string OriginalCode => Original?.ClassificationCode ?? string.Empty;

    /// <summary>The code in the new model; empty when the element was removed or the code is not filled.</summary>
    public string ModifiedCode => Modified?.ClassificationCode ?? string.Empty;

    /// <inheritdoc />
    public override string ToString() => $"{Kind}: {UniqueId}";
}
