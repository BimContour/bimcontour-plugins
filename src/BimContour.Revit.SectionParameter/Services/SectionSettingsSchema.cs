using System;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace BimContour.Revit.SectionParameter.Services;

/// <summary>
///     Defines the Extensible Storage schema the plugin keeps its per-document settings under: one
///     JSON payload field on a single <see cref="Autodesk.Revit.DB.DataStorage" /> element.
/// </summary>
public static class SectionSettingsSchema
{
    public const string Payload = "Payload";

    /// <summary>
    ///     The current schema. Read and write access is <see cref="AccessLevel.Public" />: the module
    ///     also runs via the Add-In Manager, where the loaded DLL carries no add-in vendor id, and a
    ///     Vendor write access would deny every write ("Writing of Entities ... is not allowed").
    ///     Access levels are frozen at schema creation, so they cannot be relaxed later.
    /// </summary>
    public static readonly Guid Identity = new("D4E1B9C3-8A2F-4F7B-9E6D-3C5A0B7F2E1A");

    /// <summary>
    ///     Looks up the schema and registers it once per session. Called on first use, not at plugin
    ///     startup, so documents that never use the plugin do not pay the registration cost.
    /// </summary>
    public static Schema Create()
    {
        var schema = Schema.Lookup(Identity);
        if (schema is not null) return schema;

        var builder = new SchemaBuilder(Identity);
        builder.SetSchemaName("BimContourSectionParameterSettingsV1");
        builder.SetDocumentation("Per-document settings of the BimContour.Revit.SectionParameter plugin");
        builder.SetReadAccessLevel(AccessLevel.Public);
        builder.SetWriteAccessLevel(AccessLevel.Public);

        builder.AddSimpleField(Payload, typeof(string));

        return builder.Finish();
    }
}
