using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Serialization;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     Reads the assignment array out of a chat completion. The parser scans the content for the
///     first useful balanced top-level array (tolerating markdown fences and surrounding prose), drops
///     rows with an unknown code or a non-positive element id, and keeps the last assignment of a
///     repeated element. An empty array is kept as a fallback and does not stop the scan.
/// </summary>
public static class AiResponseParser
{
    // Every '[' that starts a scan counts against the budget, balanced or not: a pathological answer
    // must not make the parser re-scan the tail once per bracket. The budget covers a plain answer
    // behind a hundred prose brackets and still bounds the total work at MaxCandidates scans.
    private const int MaxCandidates = 128;

    /// <summary>Parses the completion content; <see langword="null" /> means no candidate array parsed.</summary>
    public static IReadOnlyList<ElementCodeAssignment>? Parse(
        string content,
        IReadOnlyCollection<string> validCodes)
    {
        if (validCodes is null) throw new ArgumentNullException(nameof(validCodes));
        if (string.IsNullOrWhiteSpace(content)) return null;

        var codes = new HashSet<string>(
            validCodes.Where(code => code is not null).Select(code => code.Trim()),
            StringComparer.Ordinal);

        IReadOnlyList<ElementCodeAssignment>? emptyResult = null;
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

            // An empty candidate ("[]" or an array without objects) may be a prose example before
            // the real answer. Remember it and keep looking; only an all-empty response yields it.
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

    private static IReadOnlyList<ElementCodeAssignment>? TryParseCandidate(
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

            var items = new List<AssignmentDto>();

            foreach (var element in root.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object) continue;

                try
                {
                    var item = element.Deserialize<AssignmentDto>(AssignerJson.Options);
                    if (item is not null) items.Add(item);
                }
                catch (JsonException)
                {
                    // A single malformed row does not invalidate the whole array.
                }
            }

            return CollectAssignments(items, validCodes);
        }
    }

    private static List<ElementCodeAssignment> CollectAssignments(
        IEnumerable<AssignmentDto> items,
        HashSet<string> validCodes)
    {
        var assignments = new List<ElementCodeAssignment>();
        var indexByElement = new Dictionary<long, int>();

        foreach (var item in items)
        {
            if (item is null) continue;
            if (!TryReadElementId(item.ElementId, out var elementId)) continue;
            if (elementId <= 0) continue;

            var code = item.Code?.Trim();
            if (string.IsNullOrEmpty(code)) continue;
            if (!validCodes.Contains(code!)) continue;

            var assignment = new ElementCodeAssignment(elementId, code, item.Confidence, item.Reason);

            if (indexByElement.TryGetValue(elementId, out var index))
            {
                assignments[index] = assignment;
                continue;
            }

            indexByElement.Add(elementId, assignments.Count);
            assignments.Add(assignment);
        }

        return assignments;
    }

    private static bool TryReadElementId(JsonElement value, out long elementId)
    {
        elementId = 0;

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt64(out elementId),
            JsonValueKind.String => long.TryParse(
                value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out elementId),
            _ => false
        };
    }

    private sealed class AssignmentDto
    {
        public JsonElement ElementId { get; set; }

        public string? Code { get; set; }

        public double? Confidence { get; set; }

        public string? Reason { get; set; }
    }
}
