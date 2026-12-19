using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.LinkedElementFinder.Core.Geometry;
using BimContour.Revit.LinkedElementFinder.Services.Abstractions;

namespace BimContour.Revit.LinkedElementFinder.Services;

/// <summary>
///     The resolved context of one search source: the document to read elements from and the transform
///     that maps its coordinates into the host model. All values are produced and consumed inside one
///     Revit API call — the document wrapper is not kept beyond it.
/// </summary>
public sealed class SourceContext
{
    public SourceContext(string sourceKey, string sourceName, Document document, Affine3 toHost, RevitLinkInstance? linkInstance, bool isHostDocument)
    {
        SourceKey = sourceKey;
        SourceName = sourceName;
        Document = document;
        ToHost = toHost;
        LinkInstance = linkInstance;
        IsHostDocument = isHostDocument;
    }

    public string SourceKey { get; }

    public string SourceName { get; }

    public Document Document { get; }

    /// <summary>The link-to-host transform; the identity for the host document.</summary>
    public Affine3 ToHost { get; }

    public RevitLinkInstance? LinkInstance { get; }

    /// <summary>Whether the source is the host document itself.</summary>
    public bool IsHostDocument { get; }
}

/// <summary>
///     Resolves a source key back to the document behind it on every call. The source key is the only
///     stable handle (the host document itself, or <c>"link:&lt;type id&gt;"</c>), because a document
///     or link-instance wrapper must not cross API contexts.
/// </summary>
public sealed class LinkedElementLocator
{
    /// <summary>Resolves the source, or <see langword="null" /> when its link is unloaded or missing.</summary>
    public SourceContext? Resolve(Document hostDocument, string sourceKey)
    {
        if (sourceKey == LinkedElementFinderConstants.HostSourceKey)
            return new SourceContext(LinkedElementFinderConstants.HostSourceKey, "Текущий документ", hostDocument, Affine3.Identity, null, true);

        if (!TryParseLinkTypeId(sourceKey, out var linkTypeId)) return null;

        var typeId = BuildElementId(linkTypeId);
        if (typeId is null) return null;

        var instance = FindInstance(hostDocument, linkTypeId);
        var linkDocument = instance?.GetLinkDocument();
        if (instance is null || linkDocument is null) return null;

        var sourceName = hostDocument.GetElement(typeId)?.Name ?? instance.Name;
        return new SourceContext(sourceKey, sourceName, linkDocument, ToAffine(instance.GetTotalTransform()), instance, false);
    }

    /// <summary>Parses <c>"link:&lt;type id&gt;"</c> into the link type id.</summary>
    public static bool TryParseLinkTypeId(string? sourceKey, out long linkTypeId)
    {
        linkTypeId = 0;
        if (string.IsNullOrWhiteSpace(sourceKey)) return false;

        var key = sourceKey!;
        if (!key.StartsWith(LinkedElementFinderConstants.LinkSourceKeyPrefix, StringComparison.Ordinal)) return false;
        if (!long.TryParse(key.Substring(LinkedElementFinderConstants.LinkSourceKeyPrefix.Length), out linkTypeId)) return false;

        return linkTypeId > 0;
    }

    /// <summary>Builds the source key of a link type.</summary>
    public static string LinkSourceKey(long linkTypeId) =>
        LinkedElementFinderConstants.LinkSourceKeyPrefix + linkTypeId;

    /// <summary>
    ///     The first link instance of the given link type. Several instances of one type share the same
    ///     linked document, so any of them provides the transform for the search.
    /// </summary>
    public static RevitLinkInstance? FindInstance(Document hostDocument, long linkTypeId)
    {
        foreach (var instance in hostDocument.CollectElements().OfClass<RevitLinkInstance>().ToElements().Cast<RevitLinkInstance>())
        {
            var typeId = instance.GetTypeId();
            if (typeId is not null && typeId.ToLong() == linkTypeId) return instance;
        }

        return null;
    }

    /// <summary>Converts the Revit transform into the testable affine transform of the Core layer.</summary>
    public static Affine3 ToAffine(Transform transform) =>
        new(ToPoint3(transform.Origin), ToPoint3(transform.BasisX), ToPoint3(transform.BasisY), ToPoint3(transform.BasisZ));

    /// <summary>Converts a Core point into a Revit <see cref="XYZ" />.</summary>
    public static XYZ ToXyz(Point3 point) => new(point.X, point.Y, point.Z);

    /// <summary>Converts a Revit <see cref="XYZ" /> into a Core point.</summary>
    public static Point3 ToPoint3(XYZ point) => new(point.X, point.Y, point.Z);

    private static ElementId? BuildElementId(long value)
    {
        return ElementIdCompat.TryCreate(value, out var elementId, out _) ? elementId : null;
    }
}
