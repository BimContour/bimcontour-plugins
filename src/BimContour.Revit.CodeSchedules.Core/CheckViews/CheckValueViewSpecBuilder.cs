using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.CodeSchedules.Core.Classification;
using BimContour.Revit.CodeSchedules.Core.Naming;

namespace BimContour.Revit.CodeSchedules.Core.CheckViews;

/// <summary>
///     Builds the value check views from the classifier table: one row per paired-value variant of a
///     classifier code, i.e. per (code, paired parameter, value) triple. A paired column of the
///     table stores a checkbox next to a text value (e.g. «Demo_Тип помещения» with «Собственник
///     (офис)»), so a code with many such rows carries a list of valid values; every value becomes
///     its own check view filtered by the code and by that value. Rows without a text code and
///     unpaired fields say nothing about a code's values and are skipped.
/// </summary>
public static class CheckValueViewSpecBuilder
{
    /// <summary>
    ///     The separator of the key parts: a unit separator, which no code, parameter name or value
    ///     of the table contains, so keys of different triples never collide.
    /// </summary>
    private const char KeySeparator = '\u001F';

    /// <summary>
    ///     Builds one row per (code, parameter, value) triple, in the table's order: codes first,
    ///     then the values of each parameter, both by first appearance. Two triples may sanitize to
    ///     the same view name; the later row gets a numeric suffix, so it does not collide with the
    ///     earlier view forever.
    /// </summary>
    /// <param name="table">The parsed classifier table.</param>
    /// <returns>The check-view specs in the table's order.</returns>
    public static IReadOnlyList<CheckViewSpec> Build(ClassifierTable table)
    {
        if (table is null) throw new ArgumentNullException(nameof(table));

        var rows = new List<CheckViewSpec>();
        var takenViewNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var takenTemplateNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var group in GroupByCode(table.Rows).Values)
        {
            var code = group[0].Code!;
            var description = group
                .Select(row => row.Description)
                .FirstOrDefault(value => value.Length > 0)
                ?? string.Empty;
            var categoryNames = Distinct(group.Select(row => row.CategoryName));

            var variants = CollectVariants(group);

            // One parameter-typed value per code needs no parameter in the name: the view reads
            // «12.03 Собственник (офис)». When a code lists values of several parameters, the name
            // says which parameter the value belongs to.
            var qualifyWithParameter = variants
                .Select(variant => variant.ParameterName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count() > 1;

            foreach (var variant in variants)
            {
                rows.Add(new CheckViewSpec(
                    KeyOf(code, variant.ParameterName, variant.Value),
                    code,
                    description,
                    categoryNames,
                    UniqueName(ViewNameFor(code, variant, qualifyWithParameter), takenViewNames),
                    UniqueName(TemplateNameFor(code, variant, qualifyWithParameter), takenTemplateNames),
                    new CheckViewValueFilter(variant.ParameterName, variant.Value)));
            }
        }

        return rows;
    }

    /// <summary>
    ///     The row key, unique within the batch: the code, the parameter and the value separated by
    ///     the unit separator.
    /// </summary>
    private static string KeyOf(string code, string parameterName, string value) =>
        code + KeySeparator + parameterName + KeySeparator + value;

    private static string ViewNameFor(string code, (string ParameterName, string Value) variant, bool qualifyWithParameter) =>
        RevitNameSanitizer.Sanitize(NameStem(code, variant, qualifyWithParameter), "Вид");

    private static string TemplateNameFor(string code, (string ParameterName, string Value) variant, bool qualifyWithParameter) =>
        RevitNameSanitizer.Sanitize("Шаблон " + NameStem(code, variant, qualifyWithParameter), "Шаблон вида");

    /// <summary>
    ///     The name stem shared by the view and its template: «&lt;Код&gt; &lt;Значение&gt;», with
    ///     the parameter in parentheses when the code carries several value parameters.
    /// </summary>
    private static string NameStem(string code, (string ParameterName, string Value) variant, bool qualifyWithParameter) =>
        qualifyWithParameter
            ? code + " " + variant.Value + " (" + variant.ParameterName + ")"
            : code + " " + variant.Value;

    /// <summary>
    ///     The paired values of the group's rows: parameter first-appearance order, values of each
    ///     parameter in row order, deduplicated case-insensitively.
    /// </summary>
    private static List<(string ParameterName, string Value)> CollectVariants(IReadOnlyList<ClassifierRow> rows)
    {
        var parameters = new List<string>();
        var valuesByParameter = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var seenValues = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            foreach (var field in row.Fields)
            {
                if (!field.IsPaired || field.Value is null) continue;

                if (!valuesByParameter.TryGetValue(field.Name, out var values))
                {
                    parameters.Add(field.Name);
                    values = new List<string>();
                    valuesByParameter.Add(field.Name, values);
                    seenValues.Add(field.Name, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                }

                if (!seenValues[field.Name].Add(field.Value)) continue;
                values.Add(field.Value);
            }
        }

        var variants = new List<(string ParameterName, string Value)>();
        foreach (var parameter in parameters)
        {
            foreach (var value in valuesByParameter[parameter])
                variants.Add((parameter, value));
        }

        return variants;
    }

    /// <summary>
    ///     Groups the rows by their text code, keeping the first-appearance order and dropping the
    ///     code-less rows of the rooms block: a view filtered by a value needs a code to filter by.
    /// </summary>
    private static Dictionary<string, List<ClassifierRow>> GroupByCode(IReadOnlyList<ClassifierRow> rows)
    {
        var groups = new Dictionary<string, List<ClassifierRow>>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var code = row.Code;
            if (code is null) continue;

            if (!groups.TryGetValue(code, out var group))
            {
                group = new List<ClassifierRow>();
                groups.Add(code, group);
            }

            group.Add(row);
        }

        return groups;
    }

    private static IReadOnlyList<string> Distinct(IEnumerable<string> values)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();

        foreach (var value in values)
        {
            if (string.IsNullOrWhiteSpace(value) || !seen.Add(value.Trim())) continue;
            result.Add(value.Trim());
        }

        return result;
    }

    private static string UniqueName(string baseName, HashSet<string> takenNames)
    {
        var name = baseName;
        var index = 2;
        while (!takenNames.Add(name))
            name = $"{baseName} ({index++})";

        return name;
    }
}
