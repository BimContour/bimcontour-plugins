using System;
using System.Collections.Generic;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Import;

/// <summary>
///     Reads classifier codes from a <c>code;title</c> CSV text. Blank lines and lines starting with
///     <c>#</c> are skipped, as is a header whose first field is <c>код</c> or <c>code</c>.
/// </summary>
public static class CodeCsvParser
{
    private static readonly string[] LineSeparators = { "\r\n", "\n", "\r" };

    private const char ByteOrderMark = (char)0xFEFF;

    /// <summary>Parses the CSV text into entries.</summary>
    /// <exception cref="FormatException">A non-empty line has no classifier code.</exception>
    public static IReadOnlyList<CodeEntry> Parse(string csv)
    {
        if (csv is null) throw new ArgumentNullException(nameof(csv));

        var entries = new List<CodeEntry>();
        var lines = csv.TrimStart(ByteOrderMark).Split(LineSeparators, StringSplitOptions.None);

        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("#", StringComparison.Ordinal)) continue;

            var separator = line.IndexOf(';');
            var code = (separator < 0 ? line : line.Substring(0, separator)).Trim();

            if (IsHeader(code)) continue;

            if (code.Length == 0)
                throw new FormatException($"Line {index + 1}: classifier code is required");

            var title = separator < 0 ? null : line.Substring(separator + 1).Trim();
            entries.Add(new CodeEntry(code, string.IsNullOrEmpty(title) ? null : title));
        }

        return entries;
    }

    private static bool IsHeader(string field)
    {
        return string.Equals(field, "код", StringComparison.OrdinalIgnoreCase)
               || string.Equals(field, "code", StringComparison.OrdinalIgnoreCase);
    }
}
