using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     Parses a Revit shared parameter file (ФОП) — a tab-separated <c>.txt</c> — into parameter
///     definitions. Comment lines (<c>#</c>) and section headers (<c>*</c>) are ignored; <c>GROUP</c>
///     records resolve the group id into its name.
/// </summary>
public sealed class SharedParameterFileReader
{
    /// <summary>
    ///     Parses the shared parameter file content.
    /// </summary>
    public IReadOnlyList<SharedParameterDefinition> Parse(string text)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));

        var groups = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var parameters = new List<SharedParameterDefinition>();

        foreach (var rawLine in SplitLines(text))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#' || line[0] == '*') continue;

            var parts = line.Split('\t');
            switch (parts[0])
            {
                case "GROUP" when parts.Length >= 3:
                    groups[parts[1].Trim()] = parts[2].Trim();
                    break;

                case "PARAM" when parts.Length >= 4:
                    var guid = ParseGuid(parts[1]);
                    var name = parts[2].Trim();
                    var dataType = parts[3].Trim();
                    if (guid is null || name.Length == 0 || dataType.Length == 0) continue;

                    parameters.Add(new SharedParameterDefinition(
                        guid.Value,
                        name,
                        dataType,
                        At(parts, 4),
                        GroupName(groups, At(parts, 5)),
                        At(parts, 7),
                        Flag(parts, 6),
                        Flag(parts, 8)));
                    break;
            }
        }

        return parameters;
    }

    /// <summary>
    ///     Reads and parses a shared parameter file from disk. A UTF BOM is honoured when present;
    ///     otherwise strict UTF-8 is attempted, falling back to the ANSI code page Revit uses — this
    ///     keeps both legacy UTF-8 files and new CP1251 files readable.
    /// </summary>
    public IReadOnlyList<SharedParameterDefinition> Read(string path) => ReadWithDiagnostics(path).Definitions;

    /// <summary>
    ///     Reads and parses a shared parameter file from disk together with the encoding diagnostic.
    ///     Revit reads the file as ANSI (Windows-1251); a UTF-encoded file therefore loads its parameter
    ///     names into the project with broken characters.
    /// </summary>
    public SharedParameterFileReadResult ReadWithDiagnostics(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Path is required", nameof(path));

        var (text, issue) = Decode(File.ReadAllBytes(path));
        var definitions = Parse(text);

        // A degenerate file (empty or a BOM only) carries no names to damage.
        return new SharedParameterFileReadResult(definitions, definitions.Count == 0 ? null : issue);
    }

    private static (string Text, string? Issue) Decode(byte[] bytes)
    {
        if (StartsWith(bytes, 0xEF, 0xBB, 0xBF))
            return (Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), Utf8BomIssue);

        if (StartsWith(bytes, 0xFF, 0xFE))
            return (Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2), Utf16BomIssue("LE"));

        if (StartsWith(bytes, 0xFE, 0xFF))
            return (Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2), Utf16BomIssue("BE"));

        if (LooksLikeUtf16WithoutBom(bytes, out var bigEndian))
        {
            var text = bigEndian
                ? Encoding.BigEndianUnicode.GetString(bytes)
                : Encoding.Unicode.GetString(bytes);
            return (text, Utf16WithoutBomIssue(bigEndian));
        }

        try
        {
            var text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);

            // A CP1251 file whose bytes happen to form valid UTF-8 is indistinguishable here and
            // gets the UTF-8 issue. The cost is a blocked load; the file itself stays intact, so
            // the limitation is accepted.
            return (text, text.Any(character => character > 0x7F) ? Utf8WithoutBomIssue : null);
        }
        catch (DecoderFallbackException)
        {
            return (SharedParameterFileEncoding.Ansi.GetString(bytes), null);
        }
    }

    private const string Utf8BomIssue =
        "Файл сохранён в UTF-8 с BOM — Revit читает ФОП как ANSI (Windows-1251), поэтому имена, группы и описания с не-ASCII символами попадут в проект с битыми символами.";

    private const string Utf8WithoutBomIssue =
        "Файл в UTF-8 без BOM — Revit читает ФОП как ANSI (Windows-1251), поэтому имена, группы и описания с не-ASCII символами попадут в проект с битыми символами.";

    private static string Utf16BomIssue(string byteOrder)
        => $"Файл сохранён в UTF-16 ({byteOrder}) с BOM — Revit не разберёт файл, читая его как ANSI (Windows-1251): имена, группы и описания параметров с не-ASCII символами попадут в проект с битыми символами.";

    private static string Utf16WithoutBomIssue(bool bigEndian)
        => $"Файл в UTF-16 ({(bigEndian ? "BE" : "LE")}) без BOM — Revit не разберёт файл, читая его как ANSI (Windows-1251): имена, группы и описания параметров с не-ASCII символами попадут в проект с битыми символами.";

    /// <summary>
    ///     A ФОП always has ASCII headers and GUIDs, so a BOMless UTF-16 file still carries zero bytes
    ///     in every second position.
    /// </summary>
    private static bool LooksLikeUtf16WithoutBom(byte[] bytes, out bool bigEndian)
    {
        bigEndian = false;
        if (bytes.Length < 4 || bytes.Length % 2 != 0) return false;

        var pairs = Math.Min(bytes.Length, 256) / 2;
        if (pairs == 0) return false;

        var evenZeros = 0;
        var oddZeros = 0;
        for (var pair = 0; pair < pairs; pair++)
        {
            if (bytes[pair * 2] == 0) evenZeros++;
            if (bytes[pair * 2 + 1] == 0) oddZeros++;
        }

        const double zeroShare = 0.5;
        if (evenZeros >= pairs * zeroShare)
        {
            bigEndian = true;
            return true;
        }

        if (oddZeros >= pairs * zeroShare) return true;

        return false;
    }

    private static bool StartsWith(byte[] bytes, byte first, byte second, byte third)
        => bytes.Length >= 3 && bytes[0] == first && bytes[1] == second && bytes[2] == third;

    private static bool StartsWith(byte[] bytes, byte first, byte second)
        => bytes.Length >= 2 && bytes[0] == first && bytes[1] == second;

    private static Guid? ParseGuid(string value)
    {
        return Guid.TryParse(value.Trim(), out var guid) ? guid : null;
    }

    private static string GroupName(IReadOnlyDictionary<string, string> groups, string id)
    {
        var key = id.Trim();
        return groups.TryGetValue(key, out var name) ? name : string.Empty;
    }

    private static string At(IReadOnlyList<string> parts, int index)
    {
        return index < parts.Count ? parts[index].Trim() : string.Empty;
    }

    private static bool Flag(IReadOnlyList<string> parts, int index)
    {
        return index < parts.Count && parts[index].Trim() == "1";
    }

    private static IEnumerable<string> SplitLines(string text)
    {
        return text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
    }
}
