using System;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     Defines the Extensible Storage schema the plugin keeps its per-document configuration under:
///     one JSON payload field on a single <see cref="Autodesk.Revit.DB.DataStorage" /> element.
/// </summary>
internal static class FilterAssignerSettingsSchema
{
    public const string Payload = "Payload";

    /// <summary>
    ///     The current schema. Read and write access is <see cref="AccessLevel.Public" />: the module
    ///     also runs via the Add-In Manager, where the loaded DLL carries no add-in vendor id, and a
    ///     Vendor write access would deny every write ("Writing of Entities ... is not allowed").
    ///     Access levels are frozen at schema creation, so they cannot be relaxed later.
    /// </summary>
    public static readonly Guid Identity = new("4CAA2860-7077-489D-8014-44A5568D3928");

    /// <summary>
    ///     Looks up the schema and registers it once per session. Called on first use, not at plugin
    ///     startup, so documents that never use the plugin do not pay the registration cost.
    /// </summary>
    public static Schema Create()
    {
        var schema = Schema.Lookup(Identity);
        if (schema is not null) return schema;

        var builder = new SchemaBuilder(Identity);
        builder.SetSchemaName("BimContourFilterAssignerSettingsV1");
        builder.SetDocumentation("Per-document assignment configuration of the BimContour.Revit.FilterAssigner plugin");
        builder.SetReadAccessLevel(AccessLevel.Public);
        builder.SetWriteAccessLevel(AccessLevel.Public);

        builder.AddSimpleField(Payload, typeof(string));

        return builder.Finish();
    }
}
