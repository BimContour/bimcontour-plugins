using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Export;

/// <summary>
///     Builds the text of Revit's classification file — the file a project loads to fill the
///     «Код по классификатору» dropdown and the read-only «Описание по классификатору» of a type.
///     The layout is the one of Revit's own <c>UniformatClassifications.txt</c>: four tab-separated
///     columns (code, title, level, an empty category column), one line per tree node, parents
///     included. The level column is the node depth, so Revit shows the same hierarchy the «Коды»
///     tab shows.
/// </summary>
public static class RevitClassifierFile
{
    /// <summary>The extension of a Revit classification file.</summary>
    public const string Extension = ".txt";

    /// <summary>The code the plugin writes to elements outside the calculation scope.</summary>
    public const string StubCode = "999";

    /// <summary>The title written for <see cref="StubCode" />; Revit fills it into the description.</summary>
    public const string StubTitle = "Не рассчитывается";

    private const string NewLine = "\r\n";

    /// <summary>
    ///     Builds the whole file text: one line per tree node, the stub code first. The tree is
    ///     written depth-first in its own order, so every parent precedes its children.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="tree" /> is <see langword="null" />.</exception>
    public static string BuildText(ClassifierTree tree)
    {
        if (tree is null) throw new ArgumentNullException(nameof(tree));

        var builder = new StringBuilder();
        foreach (var line in BuildLines(tree))
            builder.Append(line).Append(NewLine);

        return builder.ToString();
    }

    /// <summary>The file lines without line breaks; see <see cref="BuildText" />.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="tree" /> is <see langword="null" />.</exception>
    public static IReadOnlyList<string> BuildLines(ClassifierTree tree)
    {
        if (tree is null) throw new ArgumentNullException(nameof(tree));

        var lines = new List<string>();

        // Revit fills the read-only description from the file, so an element the plugin marked as
        // out of scope would show an empty description unless its code is listed here too.
        if (!ContainsCode(tree.Roots, StubCode)) lines.Add(Line(StubCode, StubTitle, level: 1));

        Append(tree.Roots, level: 1, lines);
        return lines;
    }

    private static void Append(IReadOnlyList<CodeNode> nodes, int level, List<string> lines)
    {
        foreach (var node in nodes)
        {
            lines.Add(Line(node.Code, node.Title, level));
            Append(node.Children, level + 1, lines);
        }
    }

    private static bool ContainsCode(IReadOnlyList<CodeNode> nodes, string code)
    {
        foreach (var node in nodes)
        {
            if (string.Equals(node.Code, code, StringComparison.Ordinal)) return true;
            if (ContainsCode(node.Children, code)) return true;
        }

        return false;
    }

    /// <summary>
    ///     One tab-separated line: the code, the title, the level and an empty fourth column. The
    ///     fourth column is Revit's category column; Revit's own file leaves it empty for most
    ///     entries, and a custom file does not need it.
    /// </summary>
    private static string Line(string code, string? title, int level)
        => string.Concat(
            code,
            "\t",
            SanitizeTitle(title),
            "\t",
            level.ToString(CultureInfo.InvariantCulture),
            "\t");

    /// <summary>
    ///     Makes a title safe for a tab-separated line: a tab or a line break would split the record.
    ///     An empty or missing title stays empty — Revit shows the code alone for such a parent.
    /// </summary>
    private static string SanitizeTitle(string? title)
    {
        if (title is null) return string.Empty;

        return title
            .Replace('\t', ' ')
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Trim();
    }
}
