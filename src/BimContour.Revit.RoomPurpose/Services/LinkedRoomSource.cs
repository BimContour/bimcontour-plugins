using System.Globalization;
using Autodesk.Revit.DB;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.RoomPurpose.Services;

/// <summary>
///     One loaded Revit link that can provide adjacent rooms: the linked document, the transforms between
///     the host and the link coordinates and the link name for the log. The linked document wrapper is
///     collected and used inside the run's Revit API call — it must not outlive it.
/// </summary>
internal sealed class LinkedRoomSource
{
    private LinkedRoomSource(
        ElementId instanceId,
        string name,
        Document document,
        Transform linkToHost,
        Transform hostToLink)
    {
        InstanceId = instanceId;
        Name = name;
        Document = document;
        LinkToHost = linkToHost;
        HostToLink = hostToLink;
    }

    /// <summary>The link instance id: several instances of one link type are different room spaces.</summary>
    public ElementId InstanceId { get; }

    /// <summary>The link name shown in the run log.</summary>
    public string Name { get; }

    /// <summary>The linked document; read only inside the run that collected it.</summary>
    public Document Document { get; }

    /// <summary>The link-to-host transform (<c>GetTotalTransform</c>).</summary>
    public Transform LinkToHost { get; }

    /// <summary>The host-to-link transform: the probe points are moved into the linked document with it.</summary>
    public Transform HostToLink { get; }

    /// <summary>
    ///     Lists the loaded links of the host document that contain rooms. An unloaded link is skipped
    ///     silently; a linked document that cannot be read is skipped with a warning — the fill then
    ///     behaves as if the room were not in the link.
    /// </summary>
    public static IReadOnlyList<LinkedRoomSource> Collect(Document hostDocument, ILogger logger)
    {
        var sources = new List<LinkedRoomSource>();

        foreach (var instance in hostDocument.CollectElements().OfClass<RevitLinkInstance>().ToElements().Cast<RevitLinkInstance>())
        {
            try
            {
                var document = instance.GetLinkDocument();
                if (document is null) continue;

                // A structural or coordination link has no rooms: probing it would only spend API calls.
                if (!document.CollectElements().OfCategories(BuiltInCategory.OST_Rooms).Any()) continue;

                var linkToHost = instance.GetTotalTransform();
                sources.Add(new LinkedRoomSource(
                    instance.Id,
                    ReadName(hostDocument, instance),
                    document,
                    linkToHost,
                    linkToHost.Inverse));
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "RoomPurpose: не удалось прочитать связанную модель {LinkName} — её помещения не учитываются.",
                    SafeName(instance));
            }
        }

        return sources;
    }

    /// <summary>
    ///     The link name: the name of the link type first (it is what the user sees in the link manager),
    ///     the instance name as the fallback. A long type id truncated on Revit 2022/2023 is not resolved.
    /// </summary>
    private static string ReadName(Document hostDocument, RevitLinkInstance instance)
    {
        try
        {
            var typeId = instance.GetTypeId();
            if (typeId is not null && typeId != ElementId.InvalidElementId && typeId.ToLong() > 0)
            {
                var name = hostDocument.GetElement(typeId)?.Name;
                if (!string.IsNullOrWhiteSpace(name)) return name!;
            }
        }
        catch
        {
            // The link type may be unreadable for a broken link; the instance name is the fallback.
        }

        return SafeName(instance);
    }

    private static string SafeName(RevitLinkInstance instance)
    {
        try
        {
            return instance.Name;
        }
        catch
        {
            return instance.Id.ToLong().ToString(CultureInfo.InvariantCulture);
        }
    }
}
