using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace BimContour.Revit.ParameterValidator.Services;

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
    ///     The names that matched no model category of the document.
    /// </summary>
    public IReadOnlyList<string> UnresolvedNames { get; }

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

        return $"Категория «{string.Join("», «", fallbackNames)}» отсутствует в модели — её правила применяются к категориям: {string.Join(", ", categories)}.";
    }
}
