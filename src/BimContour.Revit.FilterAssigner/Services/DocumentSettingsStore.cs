using System;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Core.Serialization;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     Loads and saves the plugin's per-document configuration in Extensible Storage: a single
///     <see cref="DataStorage" /> element carrying one JSON payload field, so every document keeps its
///     own configuration inside the file. The service is stateless and document-agnostic; reads need
///     no transaction, writes run inside the caller's transaction.
/// </summary>
public sealed class DocumentSettingsStore
{
    private const string StorageName = "BimContour FilterAssigner Settings";

    private readonly ConfigurationSerializer _serializer;

    public DocumentSettingsStore(ConfigurationSerializer serializer)
    {
        _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
    }

    /// <summary>Loads the stored configuration, or <see langword="null" /> when the document has none.</summary>
    public AssignmentConfiguration? Load(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var storage = FindStorage(document);
        if (storage is null) return null;

        var payload = storage.LoadEntity<string>(FilterAssignerSettingsSchema.Create(), FilterAssignerSettingsSchema.Payload);
        return string.IsNullOrWhiteSpace(payload) ? null : _serializer.Deserialize(payload);
    }

    /// <summary>
    ///     Writes the configuration. Returns <see langword="false" /> when the entity could not be
    ///     stored. Requires an open transaction in the caller.
    /// </summary>
    public bool Save(Document document, AssignmentConfiguration configuration)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        var storage = FindStorage(document);
        if (storage is null)
        {
            storage = DataStorage.Create(document);
            storage.Name = StorageName;
        }

        // Deliberate deviation from the "no JSON blob in one field" rule of the Extensible Storage
        // skill: this is a small configuration payload, read and written only by the plugin itself,
        // and splitting it into arrays/maps would churn the schema for nothing.
        return storage.SaveEntity(
            FilterAssignerSettingsSchema.Create(),
            _serializer.Serialize(configuration),
            FilterAssignerSettingsSchema.Payload);
    }

    /// <summary>
    ///     Removes the stored configuration. Requires an open transaction in the caller; a document
    ///     without a payload is left untouched.
    /// </summary>
    public void Clear(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var storage = FindStorage(document);
        if (storage is null) return;

        storage.DeleteEntity(FilterAssignerSettingsSchema.Create());
    }

    private static DataStorage? FindStorage(Document document)
    {
        return (DataStorage?)document.CollectElements()
            .OfClass<DataStorage>()
            .WithExtensibleStorage(FilterAssignerSettingsSchema.Identity)
            .FirstOrDefault();
    }
}
