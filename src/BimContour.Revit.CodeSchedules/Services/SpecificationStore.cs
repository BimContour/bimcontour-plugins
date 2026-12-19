using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     One specification tab remembered for a document: the classifier code of its article. The
///     element rows are not stored — they are recomputed from the current Revit model every time
///     the specification is opened, so the saved specification is always live.
/// </summary>
public sealed class SavedSpecification
{
    /// <summary>The classifier code of the article.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>The article text at the time the specification was created.</summary>
    public string Article { get; set; } = string.Empty;

    /// <summary>When the specification was created.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>
///     The persisted shape of all documents' specification tabs. Keyed by
///     <see cref="BimContour.Revit.Ui.Services.DocumentIdentity" /> key (path + title).
/// </summary>
public sealed class SpecificationStoreData
{
    /// <summary>The specification lists by document key.</summary>
    public Dictionary<string, List<SavedSpecification>> Documents { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
///     Persists the created specification tabs per document in
///     <c>C:\Users\Public\Documents\BimContour\CodeSchedules\specifications.json</c>. The store is
///     plugin-side: specifications live in the plugin, not as Revit schedules, and survive closing
///     and reopening the document.
/// </summary>
public sealed class SpecificationStore
{
    private readonly JsonSettingsStore<SpecificationStoreData> _store;

    public SpecificationStore(JsonSettingsStore<SpecificationStoreData> store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    /// <summary>
    ///     The saved specifications of one document, oldest first; empty when the document has none
    ///     or the key is unknown.
    /// </summary>
    public IReadOnlyList<SavedSpecification> Load(string? documentKey)
    {
        if (string.IsNullOrWhiteSpace(documentKey)) return Array.Empty<SavedSpecification>();

        var key = documentKey!;
        var data = _store.Load();
        if (data.Documents is null
            || !data.Documents.TryGetValue(key, out var specifications)
            || specifications is null)
        {
            return Array.Empty<SavedSpecification>();
        }

        return specifications
            .Where(specification => specification is not null)
            .OrderBy(specification => specification.CreatedAt)
            .ToList();
    }

    /// <summary>
    ///     Replaces the saved specifications of one document. An empty list removes the document's
    ///     entry so the file does not accumulate empty records.
    /// </summary>
    public void Save(string? documentKey, IEnumerable<SavedSpecification> specifications)
    {
        if (string.IsNullOrWhiteSpace(documentKey)) return;

        var key = documentKey!;
        var data = _store.Load();
        data.Documents ??= new Dictionary<string, List<SavedSpecification>>(StringComparer.Ordinal);

        var list = specifications?.ToList() ?? new List<SavedSpecification>();
        if (list.Count == 0)
            data.Documents.Remove(key);
        else
            data.Documents[key] = list;

        _store.Save(data);
    }
}
