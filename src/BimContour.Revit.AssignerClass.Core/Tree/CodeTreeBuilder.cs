using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Uniformat;

namespace BimContour.Revit.AssignerClass.Core.Tree;

/// <summary>
///     Builds the classifier tree from the flat code list. <c>'.'</c>-separated codes are split by
///     segment; codes without a dot follow the Uniformat prefix hierarchy when a catalog is given.
///     Nodes are ordered naturally, so the numeric segment <c>10</c> follows <c>2</c>.
/// </summary>
public static class CodeTreeBuilder
{
    /// <summary>The deepest classifier hierarchy the tree accepts.</summary>
    public const int MaxSegments = 32;

    private static readonly int[] UniformatPrefixLengths = { 1, 3, 5 };

    /// <summary>Builds a deterministic tree from the entries, ignoring the Uniformat catalog.</summary>
    /// <exception cref="FormatException">
    ///     An entry has an empty code, an empty code segment or more than
    ///     <see cref="MaxSegments" /> segments, or the same full code appears twice.
    /// </exception>
    public static ClassifierTree Build(IReadOnlyList<CodeEntry> entries) => Build(entries, null);

    /// <summary>
    ///     Builds a deterministic tree from the entries. A dotted code keeps the segment hierarchy
    ///     and ignores the catalog. A code without a dot is split into Uniformat prefixes
    ///     (<c>B2010</c> gives <c>B</c> → <c>B20</c> → <c>B2010</c>) when the catalog is non-empty;
    ///     node titles come from the catalog. Without a catalog such codes stay flat.
    /// </summary>
    /// <exception cref="FormatException">
    ///     An entry has an empty code, an empty code segment or more than
    ///     <see cref="MaxSegments" /> segments, an entry is null, or the same full code appears twice.
    /// </exception>
    public static ClassifierTree Build(IReadOnlyList<CodeEntry> entries, UniformatCatalog? catalog)
    {
        if (entries is null) throw new ArgumentNullException(nameof(entries));

        var usePrefixes = catalog is not null && catalog.Entries.Count > 0;
        var root = new MutableNode(string.Empty);
        var knownCodes = new HashSet<string>(StringComparer.Ordinal);

        foreach (var entry in entries)
        {
            if (entry is null) throw new FormatException("Classifier code entry is empty");

            if (!usePrefixes || entry.Code.IndexOf('.') >= 0)
            {
                var segments = Segments(entry.Code);
                var dottedCode = string.Join(".", segments);

                if (!knownCodes.Add(dottedCode))
                    throw new FormatException($"Classifier code '{dottedCode}' is duplicated");

                Insert(root, segments, entry.Title);
                continue;
            }

            var code = entry.Code.Trim();
            if (code.Length == 0)
                throw new FormatException("Classifier code is empty");

            if (!knownCodes.Add(code))
                throw new FormatException($"Classifier code '{code}' is duplicated");

            InsertPrefixes(root, Prefixes(code), catalog!);
        }

        return new ClassifierTree(Materialize(root));
    }

    /// <summary>
    ///     Splits a dotless code into the Uniformat prefixes of 1, 3 and 5 characters followed by the
    ///     full code. A code that does not look like a Uniformat code (a letter and digits) falls back
    ///     to one-character prefixes, so <c>XYZ</c> still nests as <c>X</c> → <c>XY</c> → <c>XYZ</c>.
    /// </summary>
    private static IReadOnlyList<string> Prefixes(string code)
    {
        var prefixes = new List<string>(UniformatPrefixLengths.Length + 1);

        if (IsUniformatShaped(code))
        {
            foreach (var length in UniformatPrefixLengths)
            {
                if (code.Length > length) prefixes.Add(code.Substring(0, length));
            }
        }
        else
        {
            for (var length = 1; length < code.Length; length++)
                prefixes.Add(code.Substring(0, length));
        }

        prefixes.Add(code);
        return prefixes;
    }

    private static bool IsUniformatShaped(string code)
    {
        if (code.Length < 2 || !char.IsLetter(code[0])) return false;

        for (var index = 1; index < code.Length; index++)
        {
            if (!char.IsDigit(code[index])) return false;
        }

        return true;
    }

    private static string[] Segments(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new FormatException("Classifier code is empty");

        var rawSegments = code.Split('.');

        if (rawSegments.Length > MaxSegments)
            throw new FormatException(
                $"Classifier code '{code}' has more than {MaxSegments} segments");

        var segments = new string[rawSegments.Length];

        for (var index = 0; index < rawSegments.Length; index++)
        {
            var segment = rawSegments[index].Trim();
            if (segment.Length == 0)
                throw new FormatException($"Classifier code '{code}' contains an empty segment");

            segments[index] = segment;
        }

        return segments;
    }

    private static void Insert(MutableNode root, IReadOnlyList<string> segments, string? title)
    {
        var current = root;
        var path = new List<string>(segments.Count);

        foreach (var segment in segments)
        {
            path.Add(segment);

            if (!current.Children.TryGetValue(segment, out var child))
            {
                child = new MutableNode(string.Join(".", path));
                current.Children.Add(segment, child);
            }

            current = child;
        }

        current.Title = title;
        current.HasOwnValue = true;
    }

    private static void InsertPrefixes(
        MutableNode root,
        IReadOnlyList<string> prefixes,
        UniformatCatalog catalog)
    {
        var current = root;

        foreach (var prefix in prefixes)
        {
            if (!current.Children.TryGetValue(prefix, out var child))
            {
                child = new MutableNode(prefix);
                current.Children.Add(prefix, child);
            }

            // A node title comes from the catalog only; an unknown prefix stays untitled and the UI
            // falls back to showing the code itself.
            var catalogTitle = catalog.TryGetTitle(prefix);
            if (catalogTitle is not null) child.Title = catalogTitle;

            current = child;
        }

        current.HasOwnValue = true;
    }

    private static IReadOnlyList<CodeNode> Materialize(MutableNode node)
    {
        var children = new List<CodeNode>(node.Children.Count);

        foreach (var segment in node.Children.Keys.OrderBy(key => key, NaturalSegmentComparer.Instance))
        {
            var child = node.Children[segment];
            children.Add(new CodeNode(child.Code, child.Title, child.HasOwnValue, Materialize(child)));
        }

        return children;
    }

    private sealed class MutableNode
    {
        public MutableNode(string code)
        {
            Code = code;
        }

        public string Code { get; }

        public string? Title { get; set; }

        public bool HasOwnValue { get; set; }

        public Dictionary<string, MutableNode> Children { get; } = new(StringComparer.Ordinal);
    }

    private sealed class NaturalSegmentComparer : IComparer<string>
    {
        public static readonly NaturalSegmentComparer Instance = new();

        public int Compare(string left, string right)
        {
            var leftIsNumber = long.TryParse(left, NumberStyles.None, CultureInfo.InvariantCulture, out var leftNumber);
            var rightIsNumber = long.TryParse(right, NumberStyles.None, CultureInfo.InvariantCulture, out var rightNumber);

            if (leftIsNumber && rightIsNumber)
            {
                var numeric = leftNumber.CompareTo(rightNumber);
                return numeric != 0 ? numeric : string.CompareOrdinal(left, right);
            }

            if (leftIsNumber) return -1;
            if (rightIsNumber) return 1;

            return string.CompareOrdinal(left, right);
        }
    }
}
