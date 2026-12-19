using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.LinkedElementFinder.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LinkedElementFinder.Services;

/// <summary>
///     Lists the models the plugin can search: the host document plus every linked Revit model, one row
///     per link type (all instances of a type share the same document). Also loads an unloaded link.
/// </summary>
public sealed class LinkSourceCatalog : ILinkSourceCatalog
{
    private readonly ILogger<LinkSourceCatalog> _logger;

    /// <summary>Creates the catalog.</summary>
    public LinkSourceCatalog(ILogger<LinkSourceCatalog> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public IReadOnlyList<LinkSourceItem> GetSources(Document document)
    {
        var sources = new List<LinkSourceItem>
        {
            new(LinkedElementFinderConstants.HostSourceKey, "Текущий документ", true, true)
        };

        var seen = new HashSet<long>();
        foreach (var instance in document.CollectElements().OfClass<RevitLinkInstance>().ToElements().Cast<RevitLinkInstance>())
        {
            var typeId = instance.GetTypeId();
            if (typeId is null || typeId == ElementId.InvalidElementId) continue;

            var typeValue = typeId.ToLong();
            if (typeValue <= 0 || !seen.Add(typeValue)) continue;

            var name = document.GetElement(typeId)?.Name ?? instance.Name;
            var loaded = RevitLinkType.IsLoaded(document, typeId);
            sources.Add(new LinkSourceItem(LinkedElementLocator.LinkSourceKey(typeValue), name, false, loaded));
        }

        return sources
            .OrderBy(source => source.IsHostDocument ? 0 : 1)
            .ThenBy(source => source.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <inheritdoc />
    public bool TryLoad(Document document, string sourceKey, out string? error)
    {
        error = null;

        if (!LinkedElementLocator.TryParseLinkTypeId(sourceKey, out var typeValue))
        {
            error = "Источник не является связанной моделью.";
            return false;
        }

        if (!ElementIdCompat.TryCreate(typeValue, out var typeId, out var idError) || typeId is null)
        {
            error = idError;
            return false;
        }

        if (document.GetElement(typeId) is not RevitLinkType linkType)
        {
            error = "Связанная модель не найдена в документе.";
            return false;
        }

        if (RevitLinkType.IsLoaded(document, typeId)) return true;

        try
        {
            using var suppression = RevitApiContext.BeginFailureSuppressionScope();
            linkType.Load();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "LinkedElementFinder: не удалось загрузить связь {SourceKey}.", sourceKey);
            error = exception.Message;
            return false;
        }

        if (RevitLinkType.IsLoaded(document, typeId)) return true;

        error = "Revit не смог загрузить связанную модель (файл недоступен или связь выгружена вручную).";
        return false;
    }
}
