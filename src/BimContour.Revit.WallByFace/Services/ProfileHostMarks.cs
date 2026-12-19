using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using BimContour.Revit.WallByFace.Core.Targets;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     The occupancy marks of the profiles created by the helper-line engine: the hosted profile keeps
///     the canonical signatures of the helper lines it was created on in its Extensible Storage, so a
///     repeated run can tell which path curves already carry a profile.
/// </summary>
/// <remarks>
///     The mark is needed because a hosted sweep created on a model line is not reported by
///     <c>Element.GetDependentElements</c> / <c>HostedSweep.get_ReferenceCurve</c> the way a sweep on a
///     roof edge is (verified in Revit 2022: the dependent element is a generic <c>Element</c> and the
///     reference curve of the model-line reference is not found), while the profile element itself keeps
///     its category and supports Extensible Storage. A profile removed by the user loses the mark with
///     it, so the curve becomes free again.
/// </remarks>
internal static class ProfileHostMarks
{
    private const string SignaturesField = "HostSignatures";

    private static readonly Guid SchemaGuid = new("7a1c2e9b-3f4d-4c56-8a90-b1c2d3e4f5a6");

    private static readonly object Sync = new();
    private static Schema? _schema;

    /// <summary>
    ///     Marks the created profile with the signatures of the helper lines it covers. The caller must be
    ///     inside the transaction that created the profile; a failed mark is not worth failing the run
    ///     over — the profile itself is already created.
    /// </summary>
    /// <param name="profile">The created hosted profile element.</param>
    /// <param name="signatures">The canonical signatures of the covered helper lines.</param>
    public static void Mark(Element profile, IEnumerable<string> signatures)
    {
        if (profile is null) throw new ArgumentNullException(nameof(profile));
        if (signatures is null) throw new ArgumentNullException(nameof(signatures));

        var schema = GetSchema();
        if (schema is null) return;

        var text = string.Join(";", signatures.Where(signature => !string.IsNullOrWhiteSpace(signature)).Distinct(StringComparer.Ordinal));
        if (text.Length == 0) return;

        var entity = new Entity(schema);
        entity.Set(SignaturesField, text);

        try
        {
            profile.SetEntity(entity);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            // A profile that cannot keep the mark is still a profile; only the repeated run loses the
            // occupancy hint for its curve.
        }
    }

    /// <summary>
    ///     Tells whether the element carries the given occupied signature. The host walls of the wall-sweep
    ///     engine use the same mark to recognise their segment even when the host wall location curve was
    ///     translated in Z or rebuilt by Revit.
    /// </summary>
    /// <param name="element">The element whose mark is read.</param>
    /// <param name="signature">The canonical signature to look for.</param>
    public static bool HasSignature(Element element, string signature)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (string.IsNullOrWhiteSpace(signature)) return false;

        var schema = GetSchema();
        if (schema is null) return false;

        Entity entity;
        try
        {
            entity = element.GetEntity(schema);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            return false;
        }

        if (!entity.IsValid()) return false;

        try
        {
            var text = entity.Get<string>(SignaturesField) ?? string.Empty;
            return text.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Any(item => string.Equals(item.Trim(), signature, StringComparison.Ordinal));
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Tells whether the element carries at least one occupied signature — i.e. it was created by the
    ///     plugin, not by the user. The created wall sweeps are marked with the segment they were built on,
    ///     so a repeated run can tell its own profiles from a profile the user added by hand, even after the
    ///     profile type was renamed to the source element name.
    /// </summary>
    /// <param name="element">The element whose mark is read.</param>
    public static bool HasMark(Element element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));

        var schema = GetSchema();
        if (schema is null) return false;

        Entity entity;
        try
        {
            entity = element.GetEntity(schema);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            return false;
        }

        if (!entity.IsValid()) return false;

        try
        {
            var text = entity.Get<string>(SignaturesField) ?? string.Empty;
            return text.Trim().Length > 0;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Reads the occupied path curve signatures of the profiles of the target category: the union of
    ///     the marks of every profile element. Profiles without the mark (created by another tool or
    ///     deleted and recreated by hand) are ignored.
    /// </summary>
    /// <param name="document">The document to scan.</param>
    /// <param name="target">The profile category of the run.</param>
    public static HashSet<string> ReadOccupiedSignatures(Document document, TargetKind target)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var occupied = new HashSet<string>(StringComparer.Ordinal);
        var schema = GetSchema();
        if (schema is null) return occupied;

        var category = CategoryOf(target);
        if (category == BuiltInCategory.INVALID) return occupied;

        foreach (var element in new FilteredElementCollector(document)
                     .OfCategory(category)
                     .WhereElementIsNotElementType()
                     .ToElements())
        {
            Entity entity;
            try
            {
                entity = element.GetEntity(schema);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                continue;
            }

            if (!entity.IsValid()) continue;

            string text;
            try
            {
                text = entity.Get<string>(SignaturesField) ?? string.Empty;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                continue;
            }

            foreach (var signature in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                occupied.Add(signature.Trim());
            }
        }

        return occupied;
    }

    /// <summary>
    ///     The category of the created elements, the collector the occupancy reads run on: the hosted
    ///     sweeps of the profile targets and the walls of the edge-wall basis.
    /// </summary>
    private static BuiltInCategory CategoryOf(TargetKind target) => target switch
    {
        TargetKind.Fascia => BuiltInCategory.OST_Fascia,
        TargetKind.Gutter => BuiltInCategory.OST_Gutter,
        TargetKind.SlabEdge => BuiltInCategory.OST_EdgeSlab,
        TargetKind.Walls => BuiltInCategory.OST_Walls,
        _ => BuiltInCategory.INVALID
    };

    /// <summary>The schema of the mark, created once per Revit session.</summary>
    private static Schema? GetSchema()
    {
        lock (Sync)
        {
            if (_schema is not null) return _schema;

            var existing = Schema.Lookup(SchemaGuid);
            if (existing is not null)
            {
                _schema = existing;
                return _schema;
            }

            try
            {
                var builder = new SchemaBuilder(SchemaGuid);
                builder.SetSchemaName("BimContourProfileHost");
                builder.SetReadAccessLevel(AccessLevel.Public);
                builder.SetWriteAccessLevel(AccessLevel.Public);
                builder.AddSimpleField(SignaturesField, typeof(string));
                _schema = builder.Finish();
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                _schema = null;
            }

            return _schema;
        }
    }
}
