using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BimContour.Revit.AssignerClass.Core.Serialization;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     Reads the position description array out of a chat completion. The parser scans the content
///     for the first useful balanced top-level array (tolerating markdown fences and surrounding
///     prose), drops rows with an unknown code or an empty description, and keeps the last
///     description of a repeated code.
/// </summary>
public static class PositionContextParser
{
    // The budget bounds the total work of a pathological answer: every '[' that starts a scan
    // counts, balanced or not.
    private const int MaxCandidates = 128;

    /// <summary>
    ///     Parses the completion content; <see langword="null" /> means no candidate array parsed.
    ///     An empty array is a valid answer and yields an empty list.
    /// </summary>
    public static IReadOnlyList<(string Code, string Description)>? Parse(
        string content,
        IReadOnlyCollection<string> validCodes)
    {
        if (validCodes is null) throw new ArgumentNullException(nameof(validCodes));
        if (string.IsNullOrWhiteSpace(content)) return null;

        var codes = new HashSet<string>(
            validCodes.Where(code => code is not null).Select(code => code.Trim()),
            StringComparer.Ordinal);

        IReadOnlyList<(string Code, string Description)>? emptyResult = null;
        var candidates = 0;

        for (var start = 0; start < content.Length && candidates < MaxCandidates; start++)
        {
            if (content[start] != '[') continue;

            candidates++;

            var end = FindBalancedEnd(content, start);
            if (end < 0) continue;

            var parsed = TryParseCandidate(content.Substring(start, end - start + 1), codes);
            if (parsed is null) continue;

            if (parsed.Count > 0) return parsed;

            // An empty candidate ("[]" or an array without usable rows) may be a prose example
            // before the real answer. Remember it and keep looking; only an all-empty response
            // yields it.
            emptyResult ??= parsed;
        }

        return emptyResult;
    }

    private static int FindBalancedEnd(string content, int start)
    {
        var depth = 0;
        var inString = false;
        var escaped = false;

        for (var index = start; index < content.Length; index++)
        {
            var character = content[index];

            if (inString)
            {
                if (!AdvanceString(character, ref escaped)) inString = false;
                continue;
            }

            switch (character)
            {
                case '"':
                    inString = true;
                    break;
                case '[':
                    depth++;
                    break;
                case ']':
                    depth--;
                    if (depth == 0) return index;
                    if (depth < 0) return -1;
                    break;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Advances the escape state inside a JSON string. Returns <see langword="false" /> when the
    ///     closing quote was reached.
    /// </summary>
    private static bool AdvanceString(char character, ref bool escaped)
    {
        if (escaped)
        {
            escaped = false;
            return true;
        }

        if (character == '\\')
        {
            escaped = true;
            return true;
        }

        return character != '"';
    }

    private static IReadOnlyList<(string Code, string Description)>? TryParseCandidate(
        string candidate,
        HashSet<string> validCodes)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(candidate);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Array) return null;

            var rows = new List<(string Code, string Description)>();
            var indexByCode = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (var element in root.EnumerateArray())
                AddRow(element, validCodes, rows, indexByCode);

            return rows;
        }
    }

    /// <summary>
    ///     Reads one array element into <paramref name="rows" />: a malformed row is skipped, and a
    ///     repeated code keeps the last description.
    /// </summary>
    private static void AddRow(
        JsonElement element,
        HashSet<string> validCodes,
        List<(string Code, string Description)> rows,
        Dictionary<string, int> indexByCode)
    {
        if (element.ValueKind != JsonValueKind.Object) return;

        PositionDto? item;

        try
        {
            item = element.Deserialize<PositionDto>(AssignerJson.Options);
        }
        catch (JsonException)
        {
            // A single malformed row does not invalidate the whole array.
            return;
        }

        if (item is null) return;

        var code = item.Code?.Trim();
        var description = item.Description?.Trim();

        if (string.IsNullOrEmpty(code) || !validCodes.Contains(code!)) return;
        if (string.IsNullOrWhiteSpace(description)) return;

        if (indexByCode.TryGetValue(code!, out var index))
        {
            rows[index] = (code!, description!);
            return;
        }

        indexByCode.Add(code!, rows.Count);
        rows.Add((code!, description!));
    }

    private sealed class PositionDto
    {
        public string? Code { get; set; }

        public string? Description { get; set; }
    }
}
