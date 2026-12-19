using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace BimContour.Revit.ParameterValidator.Services;

/// <summary>
///     The reverse of a <see cref="CategoryResolution" />: for each resolved model category id, the
///     classifier table category names («aliases») it was resolved from. One category may have several
///     aliases — «Крыши» and «Кровля» both map to the roof category, and the validation rules of
///     every alias apply. Fallback ids point to the original alias as well (a glazed panel of the
///     «Витражи» fallback carries the «Витражи» rules). Built once per run, so the per-element
///     lookups stay allocation-free.
/// </summary>
public sealed class CategoryAliasMap
{
    private readonly IReadOnlyDictionary<ElementId, IReadOnlyList<string>> _aliasesById;

    /// <summary>
    ///     Builds the map from a resolved category table.
    /// </summary>
    /// <exception cref="ArgumentNullException">The resolution is <see langword="null" />.</exception>
    public CategoryAliasMap(CategoryResolution resolution)
    {
        if (resolution is null) throw new ArgumentNullException(nameof(resolution));

        var aliasesById = new Dictionary<ElementId, List<string>>();
        foreach (var pair in resolution.IdsByName)
            AddAlias(aliasesById, pair.Value, pair.Key);

        foreach (var pair in resolution.FallbackIdsByName)
        {
            foreach (var id in pair.Value)
                AddAlias(aliasesById, id, pair.Key);
        }

        var wrapped = new Dictionary<ElementId, IReadOnlyList<string>>(aliasesById.Count);
        foreach (var pair in aliasesById)
            wrapped.Add(pair.Key, pair.Value.AsReadOnly());

        _aliasesById = wrapped;
    }

    /// <summary>
    ///     The classifier table category names resolved to the element's category; empty when the category
    ///     has no rules or the element is uncategorized.
    /// </summary>
    public IReadOnlyList<string> AliasesFor(Category? category)
        => category is null ? Array.Empty<string>() : AliasesFor(category.Id);

    /// <summary>
    ///     The classifier table category names resolved to the category id; empty when none.
    /// </summary>
    public IReadOnlyList<string> AliasesFor(ElementId categoryId)
    {
        if (categoryId is null) return Array.Empty<string>();

        return _aliasesById.TryGetValue(categoryId, out var aliases)
            ? aliases
            : Array.Empty<string>();
    }

    private static void AddAlias(
        IDictionary<ElementId, List<string>> aliasesById,
        ElementId categoryId,
        string alias)
    {
        if (!aliasesById.TryGetValue(categoryId, out var aliases))
        {
            aliases = new List<string>();
            aliasesById.Add(categoryId, aliases);
        }

        if (!aliases.Contains(alias)) aliases.Add(alias);
    }
}
