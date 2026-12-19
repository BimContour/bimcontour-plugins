using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.LinkedElementFinder.Core.Results;
using BimContour.Revit.LinkedElementFinder.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LinkedElementFinder.Services;

/// <summary>
///     Resolves the typed ids in the selected sources. A found element produces one row per source
///     (the same id can legitimately exist in several links); an id no loaded selected source contains
///     produces a single «Не найден» row, so the results table always accounts for every input id.
/// </summary>
public sealed class LinkedElementSearchService : ILinkedElementSearchService
{
    private readonly ILinkSourceCatalog _catalog;
    private readonly LinkedElementLocator _locator;
    private readonly ElementBoundsExtractor _bounds;
    private readonly ILogger<LinkedElementSearchService> _logger;

    /// <summary>Creates the service.</summary>
    public LinkedElementSearchService(
        ILinkSourceCatalog catalog,
        LinkedElementLocator locator,
        ElementBoundsExtractor bounds,
        ILogger<LinkedElementSearchService> logger)
    {
        _catalog = catalog;
        _locator = locator;
        _bounds = bounds;
        _logger = logger;
    }

    /// <inheritdoc />
    public IReadOnlyList<LinkedSearchRow> Search(Document hostDocument, LinkedSearchRequest request)
    {
        var rows = new List<LinkedSearchRow>(request.ElementIds.Count);

        // The source documents are resolved once per run: resolving them per (id × source) pair would
        // re-scan every RevitLinkInstance thousands of times for a 1000-id paste.
        var contexts = ResolveContexts(hostDocument, request.SourceKeys);

        foreach (var elementId in request.ElementIds)
        {
            var idRows = new List<LinkedSearchRow>(contexts.Count);
            foreach (var context in contexts)
            {
                try
                {
                    var row = Resolve(context, elementId);
                    if (row is not null) idRows.Add(row);
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception,
                        "LinkedElementFinder: Id {ElementId} не разрешён в источнике «{SourceName}».",
                        elementId, context.SourceName);
                    idRows.Add(ErrorRow(context, elementId, exception.Message));
                }
            }

            if (idRows.Count == 0)
                rows.Add(NotFoundRow(elementId));
            else
                rows.AddRange(idRows);
        }

        return rows;
    }

    private List<SourceContext> ResolveContexts(Document hostDocument, IReadOnlyList<string> sourceKeys)
    {
        var available = _catalog.GetSources(hostDocument);
        var contexts = new List<SourceContext>(sourceKeys.Count);

        foreach (var key in sourceKeys)
        {
            var source = available.FirstOrDefault(candidate => candidate.Key == key);
            if (source is not { IsLoaded: true }) continue;

            try
            {
                var context = _locator.Resolve(hostDocument, key);
                if (context is not null) contexts.Add(context);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "LinkedElementFinder: источник «{SourceName}» не разрешён.", source.Name);
            }
        }

        return contexts;
    }

    /// <summary>Resolves the id in one source; <see langword="null" /> when the source has no such element.</summary>
    private LinkedSearchRow? Resolve(SourceContext context, long elementId)
    {
        if (!ElementIdCompat.TryCreate(elementId, out var revitId, out var idError) || revitId is null)
            return ErrorRow(context, elementId, idError ?? "Некорректный Id.");

        var element = context.Document.GetElement(revitId);
        if (element is null) return null;

        var elementBox = _bounds.Extract(element);
        var hostBox = context.ToHost.IsIdentity ? elementBox : elementBox.Transform(context.ToHost);
        var hasGeometry = !hostBox.IsEmpty && hostBox.IsValid;

        return new LinkedSearchRow
        {
            SourceKey = context.SourceKey,
            SourceName = context.SourceName,
            IsHostDocument = context.IsHostDocument,
            ElementId = elementId,
            Status = hasGeometry ? LinkedElementStatus.Found : LinkedElementStatus.FoundWithoutGeometry,
            ElementName = SafeName(element),
            CategoryName = SafeCategory(element),
            LevelName = SafeLevelName(element),
            UniqueId = SafeUniqueId(element),
            Bounds = hostBox,
            Message = hasGeometry ? null : "Геометрия элемента не читается: вид откроется, но без приближения."
        };
    }

    private static LinkedSearchRow NotFoundRow(long elementId) => new()
    {
        SourceKey = string.Empty,
        SourceName = "—",
        ElementId = elementId,
        Status = LinkedElementStatus.NotFound,
        Message = "Элемент с таким Id не найден ни в одной выбранной загруженной модели."
    };

    private static LinkedSearchRow ErrorRow(SourceContext context, long elementId, string message) => new()
    {
        SourceKey = context.SourceKey,
        SourceName = context.SourceName,
        IsHostDocument = context.IsHostDocument,
        ElementId = elementId,
        Status = LinkedElementStatus.Error,
        Message = message
    };

    private static string? SafeName(Element element)
    {
        try
        {
            return element.Name;
        }
        catch
        {
            return null;
        }
    }

    private static string? SafeCategory(Element element)
    {
        try
        {
            return element.Category?.Name;
        }
        catch
        {
            return null;
        }
    }

    private static string? SafeUniqueId(Element element)
    {
        try
        {
            return element.UniqueId;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    ///     The level name the element reports. Spatial elements (rooms, spaces) carry their own level
    ///     binding; other elements expose <c>Element.LevelId</c>. Built-in and negative ids are not
    ///     resolved: <c>GetElement</c> throws for them on Revit 2022/2023.
    /// </summary>
    private static string? SafeLevelName(Element element)
    {
        try
        {
            var levelId = element.LevelId;
            if (levelId is null || levelId == ElementId.InvalidElementId) return null;
            if (levelId.ToLong() <= 0) return null;

            return (element.Document.GetElement(levelId) as Level)?.Name;
        }
        catch
        {
            return null;
        }
    }
}
