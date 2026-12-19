using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.Services;

/// <summary>
///     Computes and applies the level fill: lists the document's levels and parameter names and, for
///     every included level, writes the configured value into the target parameter on each element of
///     that level, then persists the settings — all inside a single transaction.
/// </summary>
/// <remarks>
///     Spatial elements (rooms, spaces, areas) are assigned the level the model associates them with:
///     their bounding box is the room's volume, which can span several floors. For every other
///     element the level is its <em>geometric</em> level: the height band holding the larger part of
///     its bounding box (with the insertion point as a fallback), not the level the model associates
///     it with. MEP elements (pipes, ducts, fittings) are routinely drawn with a reference level set
///     to a different floor, and filling by association writes the wrong value on them.
/// </remarks>
public sealed class LevelParameterEngine
{
    private readonly LevelCatalogService _catalog = new();
    private readonly LevelFillApplier _applier;

    public LevelParameterEngine(ILogger<LevelParameterEngine> logger)
    {
        _applier = new LevelFillApplier(logger, _catalog, new ElementLevelResolver(logger), new LevelParameterWriter());
    }

    /// <summary>
    ///     Lists the document's levels ordered by elevation, each with its stable unique key and name.
    /// </summary>
    public IReadOnlyList<LevelIdentity> ListLevels(Document document) => _catalog.ListLevels(document);

    /// <summary>
    ///     Lists the names of parameters available in the document: shared/project parameters from the
    ///     bindings plus instance/built-in parameters gathered from model instances.
    /// </summary>
    public IReadOnlyList<string> ListParameterNames(Document document) => _catalog.ListParameterNames(document);

    /// <summary>
    ///     Lists the model categories that have at least one element in the document — the choices for
    ///     the «Кроме категорий» exclusion — ordered by name. One pass over the candidate set instead
    ///     of a query per category, so opening the window never scans the model once per category.
    /// </summary>
    public IReadOnlyList<CategoryIdentity> ListCandidateCategories(Document document) =>
        _catalog.ListCandidateCategories(document);

    /// <summary>
    ///     Element ids of the document's built-in noise categories (linked files, grids, levels,
    ///     imported objects) — the default state of the «Кроме категорий» list.
    /// </summary>
    public IReadOnlyList<long> ListDefaultExcludedCategoryIds(Document document) =>
        _catalog.ListDefaultExcludedCategoryIds(document);

    /// <summary>
    ///     Applies the settings: writes each included level's value into the target parameter on the
    ///     elements of that level and saves the settings into the document, all in one transaction.
    ///     An element is assigned to the level by the height band its geometry falls into (rooms — by
    ///     the level they are placed on); elements whose level is not included in the fill, and
    ///     elements of excluded categories, are left untouched and reported only in the summary
    ///     counters, without result rows.
    /// </summary>
    public ApplySummary Apply(Document document, LevelParameterSettings settings, Action<ProgressReport>? progress = null) =>
        _applier.Apply(document, settings, progress);
}
