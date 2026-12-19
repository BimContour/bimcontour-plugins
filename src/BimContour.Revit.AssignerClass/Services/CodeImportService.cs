using System.IO;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Import;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     Produces code entries from the two external sources of the «Справочники» tab: the element
///     types of the active document and CSV/JSON files picked by the user.
/// </summary>
internal static class CodeImportService
{
    private const string SystemFamilyName = "Системное семейство";

    /// <summary>
    ///     Reads the file with the parser matching its extension.
    /// </summary>
    /// <exception cref="FormatException">The extension is unknown or the content is malformed.</exception>
    public static IReadOnlyList<CodeEntry> ReadFile(string path)
    {
        var text = File.ReadAllText(path);
        var extension = Path.GetExtension(path).ToLowerInvariant();

        return extension switch
        {
            ".csv" => CodeCsvParser.Parse(text),
            ".json" => CodeJsonParser.Parse(text),
            _ => throw new FormatException("Поддерживаются только файлы .csv и .json")
        };
    }

    /// <summary>
    ///     Reads the non-empty string value of the code parameter from every element type of the
    ///     document — family types and system types alike. The title is «Семейство: Тип», or
    ///     «Категория: Тип» for a system type without a family name; entries are deduplicated by
    ///     code and sorted.
    /// </summary>
    public static IReadOnlyList<CodeEntry> FromDocument(Document document, string parameterName)
    {
        var entries = new List<CodeEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        var types = document.CollectElements()
            .WhereElementIsElementType()
            .OfClass<ElementType>()
            .ToElements();

        foreach (var type in types.OfType<ElementType>())
        {
            var code = ReadCode(type, parameterName);
            if (code is null || !seen.Add(code)) continue;

            entries.Add(new CodeEntry(code, BuildTitle(type)));
        }

        return entries
            .OrderBy(entry => entry.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    ///     Reads the code from one type. A type whose parameter cannot be read is skipped instead
    ///     of aborting the whole import.
    /// </summary>
    private static string? ReadCode(ElementType type, string parameterName)
    {
        try
        {
            var parameter = type.FindParameter(parameterName);
            if (parameter is null || parameter.StorageType != StorageType.String) return null;

            var code = parameter.AsString()?.Trim();
            return string.IsNullOrEmpty(code) ? null : code;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     The human-readable title of the type: the family name for family types, the category
    ///     name for system types, and «Системное семейство» when neither is available.
    /// </summary>
    private static string BuildTitle(ElementType type)
    {
        var typeName = ReadName(type);
        var familyName = ReadFamilyName(type);

        if (!string.IsNullOrWhiteSpace(familyName)) return $"{familyName}: {typeName}";

        var categoryName = type.Category?.Name;
        return string.IsNullOrWhiteSpace(categoryName)
            ? $"{SystemFamilyName}: {typeName}"
            : $"{categoryName}: {typeName}";
    }

    /// <summary>Reads the type name; an unreadable name degrades to «Тип».</summary>
    private static string ReadName(ElementType type)
    {
        try
        {
            return type.Name ?? string.Empty;
        }
        catch (Exception)
        {
            return "Тип";
        }
    }

    /// <summary>Reads the family name; system types have none and fall back to the category.</summary>
    private static string? ReadFamilyName(ElementType type)
    {
        try
        {
            return type.FamilyName;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
