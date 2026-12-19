using System;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace BimContour.Revit.LevelParameter.Services;

/// <summary>
///     Defines the Extensible Storage schema the plugin keeps its per-document settings under: one
///     JSON payload field on a single <see cref="Autodesk.Revit.DB.DataStorage" /> element.
/// </summary>
public static class LevelSettingsSchema
{
    public const string Payload = "Payload";

    /// <summary>
    ///     The current schema. Read and write access is <see cref="AccessLevel.Public" />: the module
    ///     also runs via the Add-In Manager, where the loaded DLL carries no add-in vendor id, and a
    ///     Vendor write access would deny every write ("Writing of Entities ... is not allowed").
    ///     Access levels are frozen at schema creation, so they cannot be relaxed later.
    /// </summary>
    public static readonly Guid Identity = new("B4A8D2E6-7C1F-4E9A-9D3B-5F8C1A7E2D4B");

    /// <summary>
    ///     The original schema (write access Vendor, vendor id "BimContour"). Kept only to read settings
    ///     written before the switch to Public write access — its read access was Public.
    /// </summary>
    public static readonly Guid LegacyIdentity = new("3E7C5A1B-9D2F-4E6A-8B4C-1F0D6A9E2B7C");

    /// <summary>
    ///     Looks up the schema and registers it once per session. Called on first use, not at plugin
    ///     startup, so documents that never use the plugin do not pay the registration cost.
    /// </summary>
    public static Schema Create()
    {
        var schema = Schema.Lookup(Identity);
        if (schema is not null) return schema;

        var builder = new SchemaBuilder(Identity);
        builder.SetSchemaName("BimContourLevelParameterSettingsV2");
        builder.SetDocumentation("Per-document settings of the BimContour.Revit.LevelParameter plugin");
        builder.SetReadAccessLevel(AccessLevel.Public);
        builder.SetWriteAccessLevel(AccessLevel.Public);

        builder.AddSimpleField(Payload, typeof(string));

        return builder.Finish();
    }

    /// <summary>
    ///     The legacy schema when the document carries one, or <see langword="null" />.
    /// </summary>
    public static Schema? LookupLegacy() => Schema.Lookup(LegacyIdentity);
}
