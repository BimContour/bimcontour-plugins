using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.SectionParameter.Core.Serialization;

namespace BimContour.Revit.SectionParameter.Services;

/// <summary>
///     Loads and saves the plugin's per-document settings in Extensible Storage: a single
///     <see cref="DataStorage" /> element carrying one JSON payload field, so every document keeps its
///     own settings inside the file. Bound to one document; reads need no transaction, writes run
///     inside the caller's transaction.
/// </summary>
public sealed class SectionSettingsStore
{
    private const string StorageName = "BimContour SectionParameter Settings";

    private readonly Document _document;
    private readonly Schema _schema;
    private readonly SettingsSerializer _serializer = new();

    public SectionSettingsStore(Document document)
    {
        _document = document;
        _schema = SectionSettingsSchema.Create();
    }

    /// <summary>
    ///     Loads the stored settings, or <see langword="null" /> when the document has none.
    /// </summary>
    public SectionParameterSettings? Load()
    {
        var storage = FindStorage();
        if (storage is null) return null;

        var payload = storage.LoadEntity<string>(_schema, SectionSettingsSchema.Payload);
        return string.IsNullOrWhiteSpace(payload) ? null : _serializer.Deserialize(payload);
    }

    /// <summary>
    ///     Writes the settings. Returns <see langword="false" /> when the entity could not be stored.
    ///     Requires an open transaction in the caller.
    /// </summary>
    public bool Save(SectionParameterSettings settings)
    {
        var storage = FindStorage();
        if (storage is null)
        {
            storage = DataStorage.Create(_document);
            storage.Name = StorageName;
        }

        // Deliberate deviation from the "no JSON blob in one field" rule of the Extensible Storage
        // skill: this is a small settings payload (a few hundred bytes), read and written only by
        // the plugin itself, and splitting it into arrays/maps would churn the schema for nothing.
        return storage.SaveEntity(_schema, _serializer.Serialize(settings), SectionSettingsSchema.Payload);
    }

    private DataStorage? FindStorage()
    {
        return (DataStorage?)_document.CollectElements()
            .OfClass<DataStorage>()
            .WithExtensibleStorage(SectionSettingsSchema.Identity)
            .FirstOrDefault();
    }
}
