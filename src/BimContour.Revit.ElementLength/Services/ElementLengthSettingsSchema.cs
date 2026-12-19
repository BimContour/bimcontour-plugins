using System;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace BimContour.Revit.ElementLength.Services;

/// <summary>
///     Defines the Extensible Storage schema the plugin keeps its per-document settings under: one
///     JSON payload field on a single <see cref="Autodesk.Revit.DB.DataStorage" /> element.
/// </summary>
public static class ElementLengthSettingsSchema
{
    public const string Payload = "Payload";

    /// <summary>
    ///     The schema. Read and write access is <see cref="AccessLevel.Public" />: the module also
    ///     runs via the Add-In Manager, where the loaded DLL carries no add-in vendor id, and a
    ///     Vendor write access would deny every write ("Writing of Entities ... is not allowed").
    ///     Access levels are frozen at schema creation, so they cannot be relaxed later.
    /// </summary>
    public static readonly Guid Identity = new("ECB2077F-14E5-4F5D-AEA3-48E1C8DD5278");

    /// <summary>
    ///     Looks up the schema and registers it once per session. Called on first use, not at plugin
    ///     startup, so documents that never use the plugin do not pay the registration cost.
    /// </summary>
    public static Schema Create()
    {
        var schema = Schema.Lookup(Identity);
        if (schema is not null) return schema;

        var builder = new SchemaBuilder(Identity);
        builder.SetSchemaName("BimContourElementLengthSettings");
        builder.SetDocumentation("Per-document settings of the BimContour.Revit.ElementLength plugin");
        builder.SetReadAccessLevel(AccessLevel.Public);
        builder.SetWriteAccessLevel(AccessLevel.Public);

        builder.AddSimpleField(Payload, typeof(string));

        return builder.Finish();
    }
}
