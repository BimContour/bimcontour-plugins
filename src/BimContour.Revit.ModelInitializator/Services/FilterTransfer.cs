using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     One filter of a view template with the state <c>CopyElements</c> does not carry over: its
///     position in the filter order, its graphic overrides and its visibility. The pattern ids
///     referenced by the overrides are carried together with their source names, because element
///     ids are document-local and must be remapped against the target document.
/// </summary>
public sealed class ViewFilterState
{
    public ViewFilterState(
        ElementId filterId,
        string name,
        OverrideGraphicSettings overrides,
        bool isVisible,
        IReadOnlyDictionary<ElementId, string> patternNames)
    {
        FilterId = filterId;
        Name = name;
        Overrides = overrides;
        IsVisible = isVisible;
        PatternNames = patternNames;
    }

    public ElementId FilterId { get; }

    /// <summary>
    ///     The source filter's name, the key its copy is matched by in the target. Names survive
    ///     <c>CopyElements</c> unchanged; the order of the returned ids does not, so a positional
    ///     map would be wrong.
    /// </summary>
    public string Name { get; }

    public OverrideGraphicSettings Overrides { get; }

    public bool IsVisible { get; }

    /// <summary>
    ///     The source-document pattern ids referenced by <see cref="Overrides" />, mapped to their
    ///     source names. Used to resolve the matching target patterns during the apply.
    /// </summary>
    public IReadOnlyDictionary<ElementId, string> PatternNames { get; }
}

/// <summary>
///     The filter state of a source view template, captured before its filters are copied.
/// </summary>
public sealed class TemplateFilterState
{
    public TemplateFilterState(IReadOnlyList<ViewFilterState> filters, IReadOnlyList<ElementId> nonControlledParameters)
    {
        Filters = filters;
        NonControlledParameters = nonControlledParameters;
    }

    public IReadOnlyList<ViewFilterState> Filters { get; }

    public IReadOnlyList<ElementId> NonControlledParameters { get; }
}

/// <summary>
///     Transfers a view template's filter order, overrides and visibility to its copy.
///     <c>CopyElements</c> copies the filter elements but restores them in an unspecified order
///     without overrides, and returns the copied ids in an unspecified order too, so the state
///     captured on the source is replayed on the copy with a map built by filter names. Failures
///     are logged and never propagate, and never leave the copy with fewer filters than the copy
///     restored: a template without a matched filter state is still a usable template.
/// </summary>
public static class FilterTransfer
{
    /// <summary>
    ///     The view scale parameter. A template that does not control its scale keeps it in its
    ///     non-controlled template parameter list, which <c>CopyElements</c> drops.
    /// </summary>
    private static readonly ElementId ScaleParameterId = BuiltInParameter.VIEW_SCALE.ToElementId();

    /// <summary>
    ///     Captures the ordered filters with their overrides, visibility and override pattern
    ///     names, and the non-controlled template parameters. Returns null when the state cannot
    ///     be read.
    /// </summary>
    public static TemplateFilterState? Capture(View source, ILogger logger)
    {
        try
        {
            var document = source.Document;
            var filters = new List<ViewFilterState>();
            foreach (var filterId in source.GetOrderedFilters())
            {
                var overrides = source.GetFilterOverrides(filterId);
                filters.Add(new ViewFilterState(
                    filterId,
                    filterId.ToElementOrDefault(document)?.Name ?? string.Empty,
                    overrides,
                    source.GetFilterVisibility(filterId),
                    PatternNames(document, overrides)));
            }

            return new TemplateFilterState(filters, source.GetNonControlledTemplateParameterIds().ToList());
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Не удалось прочитать фильтры шаблона «{Name}»", source.Name);
            return null;
        }
    }

    /// <summary>
    ///     Maps the captured source filter ids to the ids of their copies in the target by name.
    ///     The filters restored on the copy itself are matched first, then the remaining copied
    ///     ids. <c>CopyElements</c> does not document the order of the ids it returns (it does
    ///     not match the input order), so mapping by position would mix the filters up. Filters
    ///     that cannot be matched are logged and left out of the map. A mapping failure returns
    ///     an empty map — the safeguard must never break the load.
    /// </summary>
    public static IReadOnlyDictionary<ElementId, ElementId> MapFilterIdsByName(
        Document target,
        View copy,
        IReadOnlyList<ViewFilterState> filters,
        IReadOnlyList<ElementId> copiedIds,
        ILogger logger)
    {
        try
        {
            var map = new Dictionary<ElementId, ElementId>();
            var claimed = new HashSet<ElementId>();
            var ownFilters = copy.GetFilters().ToList();

            foreach (var filter in filters)
            {
                if (string.IsNullOrEmpty(filter.Name))
                {
                    logger.LogWarning("Фильтр шаблона «{Template}» без имени пропущен при переносе", copy.Name);
                    continue;
                }

                var match = UnclaimedNamed(ownFilters, target, filter.Name, claimed)
                            ?? UnclaimedNamed(copiedIds, target, filter.Name, claimed);
                if (match is null)
                    logger.LogWarning("Фильтр «{Name}» не найден после копирования шаблона «{Template}»", filter.Name, copy.Name);
                else
                    map[filter.FilterId] = match;
            }

            return map;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Не удалось сопоставить фильтры шаблона «{Name}» — они останутся как после копирования", copy.Name);
            return new Dictionary<ElementId, ElementId>();
        }
    }

    /// <summary>
    ///     Replays the captured state on the copy: removes the mapped filters, re-adds them in
    ///     the source order with their overrides and visibility, and restores the non-controlled
    ///     template parameters when the source did not control its scale. Filters the map does
    ///     not cover stay on the copy as <c>CopyElements</c> restored them; an empty map skips
    ///     the replay entirely, so a failed match never strips the template. The override pattern
    ///     ids are remapped to the target document by name; a pattern missing from the target is
    ///     dropped with a warning instead of failing the transfer.
    /// </summary>
    public static void Apply(
        View copy,
        TemplateFilterState state,
        IReadOnlyDictionary<ElementId, ElementId> filterIdMap,
        IReadOnlyDictionary<string, FillPatternElement> fillPatterns,
        IReadOnlyDictionary<string, LinePatternElement> linePatterns,
        ILogger logger)
    {
        try
        {
            if (filterIdMap.Count == 0)
            {
                logger.LogWarning("Фильтры шаблона «{Name}» не сопоставлены — они остаются как после копирования", copy.Name);
                RestoreNonControlledTemplateParameters(copy, state);
                return;
            }

            // Only the mapped filters are replayed: the rest keep the state CopyElements
            // restored for them, so a partial map never leaves the template with fewer filters.
            var replayed = new HashSet<ElementId>(filterIdMap.Values);
            foreach (var filterId in copy.GetFilters().ToList())
                if (replayed.Contains(filterId))
                    copy.RemoveFilter(filterId);

            foreach (var filter in state.Filters)
            {
                if (!filterIdMap.TryGetValue(filter.FilterId, out var copiedId)) continue;

                try
                {
                    copy.AddFilter(copiedId);
                    copy.SetFilterOverrides(copiedId, FilterPatternRemap.Remap(filter, fillPatterns, linePatterns, logger));
                    copy.SetFilterVisibility(copiedId, filter.IsVisible);
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Не удалось перенести фильтр «{Name}» шаблона «{Template}»", filter.Name, copy.Name);
                }
            }

            RestoreNonControlledTemplateParameters(copy, state);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Не удалось перенести фильтры шаблона «{Name}»", copy.Name);
        }
    }

    /// <summary>
    ///     The target document's fill patterns by name. Built once per load and shared by every
    ///     template's apply.
    /// </summary>
    public static IReadOnlyDictionary<string, FillPatternElement> FillPatternsByName(Document document)
    {
        var map = new Dictionary<string, FillPatternElement>(StringComparer.Ordinal);
        foreach (var pattern in document.CollectElements().OfClass<FillPatternElement>().ToElements().Cast<FillPatternElement>())
            if (!string.IsNullOrEmpty(pattern.Name) && !map.ContainsKey(pattern.Name))
                map[pattern.Name] = pattern;

        return map;
    }

    /// <summary>
    ///     The target document's line patterns by name. Built once per load and shared by every
    ///     template's apply.
    /// </summary>
    public static IReadOnlyDictionary<string, LinePatternElement> LinePatternsByName(Document document)
    {
        var map = new Dictionary<string, LinePatternElement>(StringComparer.Ordinal);
        foreach (var pattern in document.CollectElements().OfClass<LinePatternElement>().ToElements().Cast<LinePatternElement>())
            if (!string.IsNullOrEmpty(pattern.Name) && !map.ContainsKey(pattern.Name))
                map[pattern.Name] = pattern;

        return map;
    }

    private static IReadOnlyDictionary<ElementId, string> PatternNames(Document document, OverrideGraphicSettings overrides)
    {
        var names = new Dictionary<ElementId, string>();
        CollectPatternName(document, overrides.SurfaceForegroundPatternId, names);
        CollectPatternName(document, overrides.SurfaceBackgroundPatternId, names);
        CollectPatternName(document, overrides.CutForegroundPatternId, names);
        CollectPatternName(document, overrides.CutBackgroundPatternId, names);
        CollectPatternName(document, overrides.ProjectionLinePatternId, names);
        CollectPatternName(document, overrides.CutLinePatternId, names);
        return names;
    }

    private static void CollectPatternName(Document document, ElementId id, IDictionary<ElementId, string> names)
    {
        // Built-in ids (e.g. the solid line pattern) are negative and document-independent:
        // they need no remapping and must not be dereferenced — GetElement throws on negative
        // ids in Revit 2022/2023.
        if (id.ToLong() <= 0 || names.ContainsKey(id)) return;
        if (id.ToElementOrDefault(document) is Element element && !string.IsNullOrEmpty(element.Name))
            names[id] = element.Name;
    }

    /// <summary>
    ///     The first unclaimed candidate filter whose name equals the filter name, or null when
    ///     there is none or several (an ambiguous name maps nothing). A match is claimed so a
    ///     duplicate name cannot be assigned twice.
    /// </summary>
    private static ElementId? UnclaimedNamed(
        IEnumerable<ElementId> candidates,
        Document target,
        string name,
        ISet<ElementId> claimed)
    {
        ElementId? found = null;
        var ambiguous = false;
        foreach (var id in candidates)
        {
            if (claimed.Contains(id)) continue;
            if (id.ToElementOrDefault(target) is not ParameterFilterElement element) continue;
            if (!string.Equals(element.Name, name, StringComparison.Ordinal)) continue;

            if (found is null) found = id;
            else ambiguous = true;
        }

        if (ambiguous) return null;
        if (found is not null) claimed.Add(found);
        return found;
    }

    private static void RestoreNonControlledTemplateParameters(View copy, TemplateFilterState state)
    {
        if (!state.NonControlledParameters.Contains(ScaleParameterId)) return;

        copy.SetNonControlledTemplateParameterIds(state.NonControlledParameters.ToList());
    }
}
