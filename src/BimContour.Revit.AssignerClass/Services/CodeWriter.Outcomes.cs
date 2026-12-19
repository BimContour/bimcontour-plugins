using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.AssignerClass.Core.Definitions;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     Helpers of <see cref="CodeWriter" />: unique type names and the per-row outcome projection of
///     the applied plan.
/// </summary>
public sealed partial class CodeWriter
{
    /// <summary>
    ///     The names of every element type in the document. Checking them up front turns a Revit
    ///     duplicate-name exception into a deterministic « (2)» suffix.
    /// </summary>
    private HashSet<string> CollectTypeNames(Document document)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var type in document.CollectElements()
                     .WhereElementIsElementType()
                     .ToElements()
                     .OfType<ElementType>())
            names.Add(SafeTypeName(type));

        return names;
    }

    /// <summary>
    ///     The name of a type element. Reading <c>ElementType.Name</c> may throw for a corrupted or
    ///     in-place type; one such type must not abort the whole write pass.
    /// </summary>
    private string SafeTypeName(ElementType type)
    {
        try
        {
            return type.Name ?? "Тип";
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "AssignerClass: не удалось прочитать имя типа {TypeId}.",
                type.Id.ToLong());
            return "Тип";
        }
    }

    /// <summary>The type name for a progress message; a missing or unreadable type falls back to its id.</summary>
    private string DisplayTypeName(Document document, long typeElementId)
    {
        var type = typeElementId.ToElementId().ToElement<ElementType>(document);
        return type is null ? typeElementId.ToString() : SafeTypeName(type);
    }

    private static string UniqueTypeName(HashSet<string> typeNames, string baseName, string code)
    {
        var root = $"{baseName} (код {code})";
        var candidate = root;
        var suffix = 2;

        while (!typeNames.Add(candidate))
            candidate = $"{root} ({suffix++})";

        return candidate;
    }

    private static IReadOnlyList<(long ElementId, WriteStatus Status, string? Reason)> BuildRowOutcomes(
        WritePlan plan,
        Dictionary<long, (WriteStatus Status, string? Reason)> elementOutcomes,
        Dictionary<string, (WriteStatus Status, string? Reason)> typeOutcomes)
    {
        var rows = new List<(long ElementId, WriteStatus Status, string? Reason)>(plan.Rows.Count);

        foreach (var row in plan.Rows)
        {
            if (row.Status == WriteStatus.WrittenToType)
            {
                var outcome = typeOutcomes.TryGetValue(row.TypeId, out var value)
                    ? value
                    : (WriteStatus.Failed, (string?)"Строка не была обработана.");
                rows.Add((row.ElementId, outcome.Item1, outcome.Item2));
                continue;
            }

            if (row.Status == WriteStatus.DuplicatedType)
            {
                var outcome = elementOutcomes.TryGetValue(row.ElementId, out var value)
                    ? value
                    : (WriteStatus.Failed, (string?)"Строка не была обработана.");
                rows.Add((row.ElementId, outcome.Item1, outcome.Item2));
                continue;
            }

            // Unchanged and NoAssignment rows were not written; their planned status stands.
            rows.Add((row.ElementId, row.Status, null));
        }

        return rows;
    }
}
