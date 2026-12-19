using BimContour.Revit.LinkedElementFinder.Core.Geometry;

namespace BimContour.Revit.LinkedElementFinder.Core.Results;

/// <summary>
///     One row of the search result: an element id resolved in one source. The row carries plain data
///     only — the source is identified by <see cref="SourceKey" />, never by a Revit
///     <c>Document</c>/<c>RevitLinkInstance</c> wrapper, because the wrapper is not stable across API
///     contexts (see the document-identity gotcha in AGENTS.md).
/// </summary>
public sealed class LinkedSearchRow
{
    /// <summary>The source key from the catalog: <c>"host"</c> or <c>"link:&lt;type id&gt;"</c>.</summary>
    public string SourceKey { get; set; } = string.Empty;

    /// <summary>The source name shown in the table (the link name, or «Текущий документ»).</summary>
    public string SourceName { get; set; } = string.Empty;

    /// <summary>Whether the element was resolved in the host document itself.</summary>
    public bool IsHostDocument { get; set; }

    /// <summary>The element id the user searched for.</summary>
    public long ElementId { get; set; }

    /// <summary>The lookup outcome.</summary>
    public LinkedElementStatus Status { get; set; }

    /// <summary>The element name (type name, family name, room number — whatever Revit reports).</summary>
    public string? ElementName { get; set; }

    /// <summary>The category name, for the results table.</summary>
    public string? CategoryName { get; set; }

    /// <summary>The level name, when the element exposes one.</summary>
    public string? LevelName { get; set; }

    /// <summary>The element's <c>UniqueId</c>, the id that survives a copy between models.</summary>
    public string? UniqueId { get; set; }

    /// <summary>The element box transformed into host coordinates; empty when it could not be measured.</summary>
    public Bounds3 Bounds { get; set; }

    /// <summary>The reason of a failed lookup, shown in the results table.</summary>
    public string? Message { get; set; }

    /// <summary>Whether the row carries a usable box for the section box.</summary>
    public bool HasBounds => !Bounds.IsEmpty && Bounds.IsValid;
}
