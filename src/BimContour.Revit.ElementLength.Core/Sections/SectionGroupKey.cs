using System;
using System.Globalization;

namespace BimContour.Revit.ElementLength.Core.Sections;

/// <summary>
///     The grouping key of a section signature: «approximately equal geometry». The width and
///     height are rounded to a whole millimeter; the area falls into a bucket that grows with the
///     area itself — a 20 mm² step up to 500 mm², then the geometric grid <c>500 · 1.04ᵏ</c>
///     (≈ ±2 %), so profiles that differ only by modelling noise (1280/1275/1270 mm²) share a key,
///     while genuinely different thicknesses (270 vs 305 mm², 6144 vs 9380 mm²) do not. Immutable,
///     with value equality — the key is also the identity under which the assigned mass is
///     persisted.
/// </summary>
public sealed class SectionGroupKey : IEquatable<SectionGroupKey>
{
    public SectionGroupKey(double widthMm, double heightMm, double areaMm2)
    {
        WidthMm = (int)Math.Round(widthMm, MidpointRounding.AwayFromZero);
        HeightMm = (int)Math.Round(heightMm, MidpointRounding.AwayFromZero);
        AreaBucketIndex = ComputeAreaBucketIndex(areaMm2);
    }

    public SectionGroupKey(int widthMm, int heightMm, int areaBucketIndex)
    {
        WidthMm = widthMm;
        HeightMm = heightMm;
        AreaBucketIndex = areaBucketIndex;
    }

    /// <summary>The section width rounded to a whole millimeter.</summary>
    public int WidthMm { get; }

    /// <summary>The section height rounded to a whole millimeter.</summary>
    public int HeightMm { get; }

    /// <summary>The index of the area bucket the section area falls into.</summary>
    public int AreaBucketIndex { get; }

    public bool Equals(SectionGroupKey? other) =>
        other is not null
        && WidthMm == other.WidthMm
        && HeightMm == other.HeightMm
        && AreaBucketIndex == other.AreaBucketIndex;

    public override bool Equals(object? obj) => obj is SectionGroupKey other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            var hash = WidthMm;
            hash = (hash * 397) ^ HeightMm;
            hash = (hash * 397) ^ AreaBucketIndex;
            return hash;
        }
    }

    /// <summary>
    ///     The stable text form of the key, used as the identity of the assigned mass in the
    ///     per-document settings: <c>WxH#bucket</c> (for example <c>200x200#94</c> — an SHS200x10
    ///     with a 7600 mm² area).
    /// </summary>
    public override string ToString() =>
        WidthMm.ToString(CultureInfo.InvariantCulture)
        + "x" + HeightMm.ToString(CultureInfo.InvariantCulture)
        + "#" + AreaBucketIndex.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    ///     Parses the text form produced by <see cref="ToString" />. Returns <see langword="false" />
    ///     for anything else, so a payload written by a future version can never crash the load.
    /// </summary>
    public static bool TryParse(string? text, out SectionGroupKey key)
    {
        key = null!;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var payload = text!;
        var hash = payload.IndexOf('#');
        if (hash <= 0 || hash == payload.Length - 1) return false;

        var cross = payload.IndexOf("x", 0, hash, StringComparison.OrdinalIgnoreCase);
        if (cross <= 0 || cross == hash - 1) return false;

        if (!int.TryParse(payload.Substring(0, cross), NumberStyles.Integer, CultureInfo.InvariantCulture, out var width)) return false;
        if (!int.TryParse(payload.Substring(cross + 1, hash - cross - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var height)) return false;
        if (!int.TryParse(payload.Substring(hash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bucket)) return false;

        key = new SectionGroupKey(width, height, bucket);
        return true;
    }

    /// <summary>
    ///     The bucket index of the section area. The grid grows with the area, so the relative
    ///     tolerance stays ≈ ±2 % at any size: a fixed 20 mm² step up to 500 mm², then the
    ///     geometric grid <c>500 · 1.04ᵏ</c>. The pieces meet at index 25 without a jump
    ///     (490 → 25, 500 → 25), and the index never decreases as the area grows.
    /// </summary>
    private static int ComputeAreaBucketIndex(double areaMm2)
    {
        if (areaMm2 < 500.0)
            return (int)Math.Round(areaMm2 / 20.0, MidpointRounding.AwayFromZero);

        var gridStep = Math.Log(areaMm2 / 500.0) / Math.Log(1.04);
        return 25 + (int)Math.Round(gridStep, MidpointRounding.AwayFromZero);
    }
}
