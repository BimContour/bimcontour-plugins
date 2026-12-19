using System;
using System.Collections.Generic;
using System.IO;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Tree;

namespace BimContour.Revit.AssignerClass.Core.Uniformat;

/// <summary>
///     The built-in Uniformat 2010 classification: the full code list of levels 1-5 with their
///     English titles, taken from Revit's <c>UniformatClassifications.txt</c> — the same file that
///     feeds the «Код по классификатору» (Assembly Code) dropdown. The catalog is hierarchical by
///     code prefix, so <see cref="BuildTree" /> builds the tree from the codes themselves rather
///     than from any dot-separated segments.
/// </summary>
public sealed class UniformatCatalog
{
    /// <summary>
    ///     The manifest name of the embedded classification resource, in the TSV format of Revit's
    ///     <c>UniformatClassifications.txt</c>: <c>code \t title \t level \t builtInParameterId</c>.
    /// </summary>
    public const string ResourceName = "BimContour.Revit.AssignerClass.Core.Resources.UniformatClassifications.txt";

    private readonly Dictionary<string, string> _titles;

    /// <summary>Creates a catalog from the given entries, sorted by code.</summary>
    /// <exception cref="FormatException">
    ///     An entry is empty, its code or title is blank, or the same code appears twice.
    /// </exception>
    internal UniformatCatalog(IReadOnlyList<CodeEntry> entries)
    {
        if (entries is null) throw new ArgumentNullException(nameof(entries));

        var sorted = new List<CodeEntry>(entries.Count);
        var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            if (entry is null) throw new FormatException("Uniformat catalog entry is empty");

            var code = entry.Code.Trim();
            if (code.Length == 0)
                throw new FormatException("Uniformat catalog entry has an empty code");
            if (string.IsNullOrWhiteSpace(entry.Title))
                throw new FormatException($"Uniformat catalog entry '{code}' has an empty title");
            if (titles.ContainsKey(code))
                throw new FormatException($"Uniformat catalog code '{code}' is duplicated");

            var title = entry.Title!.Trim();
            titles.Add(code, title);
            sorted.Add(new CodeEntry(code, title));
        }

        sorted.Sort((left, right) => string.CompareOrdinal(left.Code, right.Code));
        Entries = sorted;
        _titles = titles;
    }

    /// <summary>The catalog entries ordered by code.</summary>
    public IReadOnlyList<CodeEntry> Entries { get; }

    /// <summary>Loads the catalog from the embedded classification resource.</summary>
    /// <exception cref="FormatException">The resource is missing, empty or malformed.</exception>
    public static UniformatCatalog Load()
    {
        var assembly = typeof(UniformatCatalog).Assembly;

        using var stream = assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new FormatException(
                               $"Embedded resource '{ResourceName}' was not found in assembly " +
                               $"'{assembly.GetName().Name}'");

        using var reader = new StreamReader(stream);
        var payload = reader.ReadToEnd();
        if (string.IsNullOrWhiteSpace(payload))
            throw new FormatException("Uniformat classification resource is empty");

        var entries = new List<CodeEntry>();

        foreach (var line in payload.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0) continue;

            // The Revit file format: code \t title \t level \t builtInParameterId. Only the
            // code and the title drive the tree; the level and the parameter id are Revit's own.
            var columns = trimmed.Split('\t');
            if (columns.Length < 2)
                throw new FormatException(
                    $"Uniformat classification resource line '{trimmed}' has no title column");

            var code = columns[0].Trim();
            var title = columns[1].Trim();
            if (code.Length == 0)
                throw new FormatException(
                    $"Uniformat classification resource line '{trimmed}' has an empty code");
            if (title.Length == 0)
                throw new FormatException(
                    $"Uniformat classification resource entry '{code}' has an empty title");

            entries.Add(new CodeEntry(code, title));
        }

        if (entries.Count == 0)
            throw new FormatException("Uniformat classification resource has no entries");

        return new UniformatCatalog(entries);
    }

    /// <summary>Gets the title of the code, or <see langword="null" /> when the catalog has none.</summary>
    public string? TryGetTitle(string code)
        => code is not null && _titles.TryGetValue(code, out var title) ? title : null;

    /// <summary>Builds the catalog's prefix hierarchy.</summary>
    public ClassifierTree BuildTree() => CodeTreeBuilder.Build(Entries, this);
}
