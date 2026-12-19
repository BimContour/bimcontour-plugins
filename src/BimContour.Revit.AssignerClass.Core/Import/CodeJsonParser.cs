using System;
using System.Collections.Generic;
using System.Text.Json;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Import;

/// <summary>
///     Reads classifier codes from either a code library file payload (<c>{ "version", "codes" }</c>)
///     or a bare array of <see cref="CodeEntry" /> items. Both shapes are mapped from one
///     <see cref="JsonDocument" /> pass, and every entry is validated with its 1-based position.
/// </summary>
public static class CodeJsonParser
{
    private const char ByteOrderMark = (char)0xFEFF;

    /// <summary>Parses the JSON text into entries.</summary>
    /// <exception cref="FormatException">The payload is empty, malformed or is neither of the two shapes.</exception>
    public static IReadOnlyList<CodeEntry> Parse(string json)
    {
        if (json is null) throw new ArgumentNullException(nameof(json));

        var payload = json.TrimStart(ByteOrderMark).Trim();
        if (payload.Length == 0) throw new FormatException("Classifier JSON is empty");

        try
        {
            using var document = JsonDocument.Parse(payload);

            return document.RootElement.ValueKind switch
            {
                JsonValueKind.Array => ReadEntries(document.RootElement),
                JsonValueKind.Object => ReadFile(document.RootElement),
                _ => throw new FormatException("Classifier JSON must be an array or an object with a 'codes' array")
            };
        }
        catch (JsonException exception)
        {
            throw new FormatException("Classifier JSON is malformed", exception);
        }
    }

    private static IReadOnlyList<CodeEntry> ReadFile(JsonElement root)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (!string.Equals(property.Name, "codes", StringComparison.OrdinalIgnoreCase)) continue;

            return property.Value.ValueKind switch
            {
                JsonValueKind.Null => Array.Empty<CodeEntry>(),
                JsonValueKind.Array => ReadEntries(property.Value),
                _ => throw new FormatException("Classifier JSON 'codes' must be an array")
            };
        }

        throw new FormatException("Classifier JSON object has no 'codes' array");
    }

    private static IReadOnlyList<CodeEntry> ReadEntries(JsonElement array)
    {
        var entries = new List<CodeEntry>(array.GetArrayLength());
        var position = 0;

        foreach (var element in array.EnumerateArray())
        {
            position++;
            entries.Add(ReadEntry(element, position));
        }

        return entries;
    }

    private static CodeEntry ReadEntry(JsonElement element, int position)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new FormatException($"Classifier JSON entry {position} is not an object");

        var code = ReadString(element, "code", position)?.Trim();
        if (string.IsNullOrWhiteSpace(code))
            throw new FormatException($"Classifier JSON entry {position} has an empty code");

        var title = ReadString(element, "title", position)?.Trim();
        return new CodeEntry(code!, title);
    }

    private static string? ReadString(JsonElement element, string name, int position)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) continue;

            return property.Value.ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.String => property.Value.GetString(),
                _ => throw new FormatException(
                    $"Classifier JSON entry {position} has a non-string '{name}' value")
            };
        }

        return null;
    }
}
