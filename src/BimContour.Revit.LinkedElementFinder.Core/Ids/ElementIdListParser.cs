using System;
using System.Collections.Generic;
using System.Globalization;

namespace BimContour.Revit.LinkedElementFinder.Core.Ids;

/// <summary>
///     Parses a user-typed list of Revit element ids. Accepted separators are <c>;</c>, <c>,</c>,
///     whitespace (including tabs and line breaks), <c>|</c>; a leading <c>#</c> is ignored, so ids
///     copied from a report or a schedule paste as-is. A pair of ids separated by a dash is a
///     range: <c>100-105</c> means 100, 101, …, 105.
/// </summary>
/// <remarks>
///     Revit element ids are positive 64-bit values (<c>ElementId(long)</c> on Revit 2024+; older
///     versions store a truncated int32, which is why negative ids must never be produced by this
///     parser). Zero, negatives and anything that is not a number widen the <see cref="ElementIdListParseResult.InvalidTokens"/>
///     list instead of throwing: the window reports them next to the search field.
/// </remarks>
public static class ElementIdListParser
{
    /// <summary>The number of ids the UI is expected to search in one run.</summary>
    public const int DefaultMaxCount = 1000;

    private static readonly char[] Separators = { ';', ',', '|', ' ', '\t', '\r', '\n' };

    /// <summary>
    ///     Parses <paramref name="text" /> into unique ids in the order they appear. Ranges are expanded,
    ///     duplicates are dropped, malformed tokens are collected, and the result is capped at
    ///     <paramref name="maxCount" /> ids (the rest is reported through
    ///     <see cref="ElementIdListParseResult.Truncated" />).
    /// </summary>
    /// <param name="text">The user input; <see langword="null" /> and whitespace parse to an empty result.</param>
    /// <param name="maxCount">The maximum number of ids to return; must be positive.</param>
    public static ElementIdListParseResult Parse(string? text, int maxCount = DefaultMaxCount)
    {
        if (maxCount <= 0) throw new ArgumentOutOfRangeException(nameof(maxCount));

        var ids = new List<long>();
        var invalid = new List<string>();
        var seen = new HashSet<long>();
        var truncated = false;

        if (string.IsNullOrWhiteSpace(text))
            return new ElementIdListParseResult(ids, invalid, truncated);

        var input = text!;
        foreach (var raw in input.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            var token = raw.Trim();
            if (token.Length == 0) continue;

            if (TryParseRange(token, out var first, out var last))
            {
                if (first <= 0 || last <= 0 || last < first)
                {
                    invalid.Add(token);
                    continue;
                }

                // A range ending at long.MaxValue must stop at the last value instead of incrementing
                // past it: the overflow would wrap to a negative id and the loop would keep adding
                // garbage until the cap fired.
                var id = first;
                while (true)
                {
                    if (!Add(id)) break;
                    if (id == last) break;
                    id++;
                }

                continue;
            }

            if (!TryParseSingle(token, out var single) || single <= 0)
            {
                invalid.Add(token);
                continue;
            }

            Add(single);
        }

        return new ElementIdListParseResult(ids, invalid, truncated);

        bool Add(long id)
        {
            if (!seen.Add(id)) return true;

            if (ids.Count >= maxCount)
            {
                truncated = true;
                return false;
            }

            ids.Add(id);
            return true;
        }
    }

    /// <summary>
    ///     Parses <c>a-b</c> (both sides positive decimal numbers). Returns <see langword="false" /> for
    ///     a token that is not a range, so the caller can try the single-id path.
    /// </summary>
    private static bool TryParseRange(string token, out long first, out long last)
    {
        first = 0;
        last = 0;

        var dash = token.IndexOf('-');
        if (dash <= 0 || dash == token.Length - 1) return false;
        if (token.IndexOf('-', dash + 1) >= 0) return false;

        var left = token.Substring(0, dash).TrimStart('#');
        var right = token.Substring(dash + 1).TrimStart('#');

        return long.TryParse(left, NumberStyles.None, CultureInfo.InvariantCulture, out first)
               && long.TryParse(right, NumberStyles.None, CultureInfo.InvariantCulture, out last);
    }

    private static bool TryParseSingle(string token, out long id)
    {
        var value = token.TrimStart('#');
        return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out id);
    }
}

/// <summary>
///     The result of <see cref="ElementIdListParser.Parse" />.
/// </summary>
public sealed class ElementIdListParseResult
{
    internal ElementIdListParseResult(List<long> ids, List<string> invalidTokens, bool truncated)
    {
        Ids = ids;
        InvalidTokens = invalidTokens;
        Truncated = truncated;
    }

    /// <summary>The unique ids in input order.</summary>
    public IReadOnlyList<long> Ids { get; }

    /// <summary>The tokens that were not valid element ids, in input order.</summary>
    public IReadOnlyList<string> InvalidTokens { get; }

    /// <summary>Whether more than the requested number of ids were supplied and the tail was dropped.</summary>
    public bool Truncated { get; }

    /// <summary>Whether at least one id was parsed.</summary>
    public bool HasIds => Ids.Count > 0;
}
