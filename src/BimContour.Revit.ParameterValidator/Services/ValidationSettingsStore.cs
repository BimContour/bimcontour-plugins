using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using BimContour.Revit.ParameterValidator.Core.Models;
using BimContour.Revit.ParameterValidator.Core.Serialization;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.ParameterValidator.Services;

/// <summary>
///     Loads and saves the plugin's per-document settings in Extensible Storage: a single
///     <see cref="DataStorage" /> element carrying one JSON payload field, so every document keeps its
///     own settings inside the file. Bound to one document; reads need no transaction, writes run
///     inside the caller's transaction.
/// </summary>
public sealed class ValidationSettingsStore
{
    private const string StorageName = "BimContour ParameterValidator Settings";

    private readonly Document _document;
    private readonly Schema _schema;
    private readonly ValidationSettingsSerializer _serializer = new();

    public ValidationSettingsStore(Document document)
    {
        _document = document;
        _schema = ValidationSettingsSchema.Create();
    }

    /// <summary>
    ///     Loads the stored settings, or <see langword="null" /> when the document has none.
    /// </summary>
    public ValidationSettings? Load()
    {
        var storage = FindStorage();
        if (storage is null) return null;

        var payload = storage.LoadEntity<string>(_schema, ValidationSettingsSchema.Payload);
        return string.IsNullOrWhiteSpace(payload) ? null : _serializer.Deserialize(payload);
    }

    /// <summary>
    ///     Writes the settings. Returns <see langword="false" /> when the entity could not be stored.
    ///     Requires an open transaction in the caller.
    /// </summary>
    public bool Save(ValidationSettings settings)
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
        return storage.SaveEntity(_schema, _serializer.Serialize(settings), ValidationSettingsSchema.Payload);
    }

    private DataStorage? FindStorage()
    {
        return (DataStorage?)_document.CollectElements()
            .OfClass<DataStorage>()
            .WithExtensibleStorage(ValidationSettingsSchema.Identity)
            .FirstOrDefault();
    }
}
