namespace BimContour.Revit.LinkedElementFinder.Services.Abstractions;

/// <summary>
///     One searchable source shown on the «Поиск» tab: the host document itself or a linked Revit
///     model. The <see cref="Key" /> is the only handle the rest of the plugin keeps — the Revit
///     <c>Document</c>/<c>RevitLinkInstance</c> behind a source is resolved again on every Revit API
///     call, because a document wrapper is not stable across API contexts.
/// </summary>
public sealed class LinkSourceItem
{
    /// <summary>Creates a source descriptor.</summary>
    /// <param name="key">The stable key: <see cref="LinkedElementFinderConstants.HostSourceKey" /> or <c>"link:&lt;type id&gt;"</c>.</param>
    /// <param name="name">The name shown in the table.</param>
    /// <param name="isHostDocument">Whether the source is the host document itself.</param>
    /// <param name="isLoaded">Whether the linked document is loaded and therefore searchable.</param>
    public LinkSourceItem(string key, string name, bool isHostDocument, bool isLoaded)
    {
        Key = key;
        Name = name;
        IsHostDocument = isHostDocument;
        IsLoaded = isLoaded;
    }

    /// <summary>The stable source key.</summary>
    public string Key { get; }

    /// <summary>The display name: the link name, or «Текущий документ».</summary>
    public string Name { get; }

    /// <summary>Whether the source is the host document.</summary>
    public bool IsHostDocument { get; }

    /// <summary>Whether the source can be searched right now.</summary>
    public bool IsLoaded { get; }
}
