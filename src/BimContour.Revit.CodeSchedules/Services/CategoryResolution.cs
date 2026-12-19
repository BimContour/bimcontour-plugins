using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     The outcome of resolving the classifier table category names against the document: the resolved
///     ids by the requested name, the fallback id sets for names whose own category does not exist
///     in the document, and the names that matched nothing.
/// </summary>
public sealed class CategoryResolution
{
    /// <summary>
    ///     Creates the resolution.
    /// </summary>
    public CategoryResolution(
        IReadOnlyDictionary<string, ElementId> idsByName,
        IReadOnlyDictionary<string, IReadOnlyList<ElementId>> fallbackIdsByName,
        IReadOnlyList<string> unresolvedNames)
    {
        IdsByName = idsByName ?? throw new ArgumentNullException(nameof(idsByName));
        FallbackIdsByName = fallbackIdsByName ?? throw new ArgumentNullException(nameof(fallbackIdsByName));
        UnresolvedNames = unresolvedNames?.ToList() ?? throw new ArgumentNullException(nameof(unresolvedNames));
    }

    /// <summary>
    ///     The resolved category ids by the requested name, in request order.
    /// </summary>
    public IReadOnlyDictionary<string, ElementId> IdsByName { get; }

    /// <summary>
    ///     The fallback category ids by the requested name: used when the name's own category does
    ///     not exist in the document.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<ElementId>> FallbackIdsByName { get; }

    /// <summary>
    ///     The resolved category ids, in request order.
    /// </summary>
    public IReadOnlyList<ElementId> CategoryIds => IdsByName.Values.ToList();

    /// <summary>
    ///     The names that matched no model category of the document.
    /// </summary>
    public IReadOnlyList<string> UnresolvedNames { get; }

    /// <summary>
    ///     The ids a position name maps to: the direct category, or the fallback category set when
    ///     the direct one does not exist in the document. Empty when the name matches nothing.
    /// </summary>
    public IReadOnlyList<ElementId> IdsFor(string name)
    {
        if (IdsByName.TryGetValue(name, out var id)) return new[] { id };
        return FallbackIdsByName.TryGetValue(name, out var fallbackIds) ? fallbackIds : Array.Empty<ElementId>();
    }

    /// <summary>
    ///     Whether the name resolved through the fallback set, not through its own category.
    /// </summary>
    public bool IsFallback(string name) => FallbackIdsByName.ContainsKey(name);

    /// <summary>
    ///     The user-facing note that the names resolved through the fallback set, with the fallback
    ///     category names in the session language.
    /// </summary>
    public string FallbackNote(Document document, IReadOnlyList<string> fallbackNames, IReadOnlyList<ElementId> ids)
    {
        var categories = ids
            .Select(id => Category.GetCategory(document, id)?.Name)
            .Where(name => name is not null)
            .Select(name => $"«{name}»");

        return $"Категория «{string.Join("», «", fallbackNames)}» отсутствует в модели — категории позиции: {string.Join(", ", categories)}.";
    }
}
