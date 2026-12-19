using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Remaps the fill and line pattern ids of a captured filter override to the target document.
///     Pattern element ids are document-local: the id captured on the source may name a different
///     element (or nothing) in the target, so the target patterns are resolved by the names
///     captured alongside the ids.
/// </summary>
internal static class FilterPatternRemap
{
    /// <summary>
    ///     Returns the overrides with every pattern id resolved against the target's pattern
    ///     dictionaries. A pattern the target lacks is dropped with a warning; a fill pattern the
    ///     target only has as a model pattern cannot be used by a filter override and is dropped
    ///     as well.
    /// </summary>
    public static OverrideGraphicSettings Remap(
        ViewFilterState filter,
        IReadOnlyDictionary<string, FillPatternElement> fillPatterns,
        IReadOnlyDictionary<string, LinePatternElement> linePatterns,
        ILogger logger)
    {
        var overrides = filter.Overrides;
        overrides.SetSurfaceForegroundPatternId(RemapFill(filter, overrides.SurfaceForegroundPatternId, fillPatterns, logger));
        overrides.SetSurfaceBackgroundPatternId(RemapFill(filter, overrides.SurfaceBackgroundPatternId, fillPatterns, logger));
        overrides.SetCutForegroundPatternId(RemapFill(filter, overrides.CutForegroundPatternId, fillPatterns, logger));
        overrides.SetCutBackgroundPatternId(RemapFill(filter, overrides.CutBackgroundPatternId, fillPatterns, logger));
        overrides.SetProjectionLinePatternId(RemapLine(filter, overrides.ProjectionLinePatternId, linePatterns, logger));
        overrides.SetCutLinePatternId(RemapLine(filter, overrides.CutLinePatternId, linePatterns, logger));
        return overrides;
    }

    private static ElementId RemapFill(
        ViewFilterState filter,
        ElementId sourceId,
        IReadOnlyDictionary<string, FillPatternElement> fillPatterns,
        ILogger logger)
    {
        if (sourceId.ToLong() <= 0) return sourceId;
        if (!filter.PatternNames.TryGetValue(sourceId, out var name) || string.IsNullOrEmpty(name)) return sourceId;

        if (fillPatterns.TryGetValue(name, out var pattern))
        {
            if (pattern.GetFillPattern().Target == FillPatternTarget.Drafting) return pattern.Id;
            logger.LogWarning("Паттерн штриховки «{Name}» фильтра «{Filter}» в модели не drafting — штриховка сброшена", name, filter.Name);
        }
        else
        {
            logger.LogWarning("Паттерн штриховки «{Name}» фильтра «{Filter}» в модели не найден — штриховка сброшена", name, filter.Name);
        }

        return ElementId.InvalidElementId;
    }

    private static ElementId RemapLine(
        ViewFilterState filter,
        ElementId sourceId,
        IReadOnlyDictionary<string, LinePatternElement> linePatterns,
        ILogger logger)
    {
        if (sourceId.ToLong() <= 0) return sourceId;
        if (!filter.PatternNames.TryGetValue(sourceId, out var name) || string.IsNullOrEmpty(name)) return sourceId;

        if (linePatterns.TryGetValue(name, out var pattern)) return pattern.Id;
        logger.LogWarning("Шаблон линий «{Name}» фильтра «{Filter}» в модели не найден — сброшен", name, filter.Name);
        return ElementId.InvalidElementId;
    }
}
