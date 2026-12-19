using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.RoomPurpose.Core.Rules;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.RoomPurpose.Services;

/// <summary>
///     Reads the document data the fill is configured from: the elements to process, the host wall
///     type parameter values, the adjacent rooms with their names and parameter values — the document's
///     own rooms and, on a side without a local room, the room of a loaded linked model — and the
///     parameter names the combos suggest.
/// </summary>
public sealed class PurposeElementCatalogService
{
    private readonly ILogger<PurposeElementCatalogService> _logger;

    public PurposeElementCatalogService(ILogger<PurposeElementCatalogService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Lists the elements the fill processes, ordered by id: every door instance and every window
    ///     instance whose family or type name marks it a hatch («люк»/«лючок»). Every element carries
    ///     its hatch flag and its family/type names for the element name rules; a regular window is not
    ///     processed at all.
    /// </summary>
    public IReadOnlyList<PurposeElement> ListElements(Document document)
    {
        var elements = new List<PurposeElement>();
        var unresolved = new List<FamilyInstance>();

        foreach (var door in ListInstances(document, BuiltInCategory.OST_Doors))
        {
            var (familyName, typeName) = ReadNames(door, unresolved);
            elements.Add(new PurposeElement(
                door,
                HatchDetector.IsHatchName(familyName, typeName),
                familyName,
                typeName));
        }

        foreach (var window in ListInstances(document, BuiltInCategory.OST_Windows))
        {
            var (familyName, typeName) = ReadNames(window, unresolved);
            if (HatchDetector.IsHatchName(familyName, typeName))
                elements.Add(new PurposeElement(window, true, familyName, typeName));
        }

        ReportUnresolvedNames(unresolved);

        return elements.OrderBy(element => element.Instance.Id.ToLong()).ToList();
    }

    /// <summary>
    ///     The door's filter parameter value as text: the instance parameter first, then the door
    ///     type's parameter («Код по классификатору» is typically a type parameter, and
    ///     <c>FindParameter</c> on the instance does not search the type). <see langword="null" />
    ///     when the parameter is absent on both levels or has no value.
    /// </summary>
    public string? DoorFilterParameterValue(FamilyInstance element, string parameterName)
    {
        var instance = ParameterText(element.FindParameter(parameterName));
        return instance ?? ParameterText(ResolveElementType(element)?.FindParameter(parameterName));
    }

    /// <summary>
    ///     The filter parameter's values on the element instance and on its type separately, as text;
    ///     <see langword="null" /> = the parameter is absent on that level. Used by the exclusion
    ///     diagnostics to tell «parameter missing» from «parameter empty» per level.
    /// </summary>
    public (string? Instance, string? Type) DoorFilterParameterValues(FamilyInstance element, string parameterName)
    {
        var instance = element.Parameters
            .Cast<Parameter>()
            .FirstOrDefault(parameter => string.Equals(parameter.Definition.Name, parameterName, StringComparison.Ordinal));
        var type = ResolveElementType(element)?.Parameters
            .Cast<Parameter>()
            .FirstOrDefault(parameter => string.Equals(parameter.Definition.Name, parameterName, StringComparison.Ordinal));

        return (ParameterText(instance), ParameterText(type));
    }

    /// <summary>
    ///     The element's type element, or <see langword="null" /> when the type id cannot be resolved
    ///     (broken families, truncated ids on Revit 2022/2023). Best-effort.
    /// </summary>
    public static FamilySymbol? ResolveElementType(FamilyInstance element)
    {
        try
        {
            return element.Symbol;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    ///     Reads the family and type names of the element. An unresolvable type or family name counts
    ///     as «no names» and is collected for the run's diagnostics: on Revit 2022/2023 a long type id
    ///     truncated to int32 makes the type unresolvable, and a window then silently drops out of the
    ///     fill.
    /// </summary>
    private static (string? FamilyName, string? TypeName) ReadNames(
        FamilyInstance element,
        List<FamilyInstance> unresolved)
    {
        try
        {
            var symbol = ResolveElementType(element);
            if (symbol is null)
            {
                unresolved.Add(element);
                return (null, null);
            }

            return (symbol.Family?.Name, symbol.Name);
        }
        catch
        {
            unresolved.Add(element);
            return (null, null);
        }
    }

    private void ReportUnresolvedNames(IReadOnlyList<FamilyInstance> unresolved)
    {
        if (unresolved.Count == 0) return;

        _logger.LogWarning(
            "RoomPurpose: не удалось прочитать имя семейства/типоразмера у {Count} элементов (id: {Ids}) — люк и имя элемента у них не определены, окна с такими именами в прогон не попадают.",
            unresolved.Count,
            string.Join(", ", unresolved.Take(10).Select(element => element.Id.ToLong())));
    }

    /// <summary>
    ///     The host wall type's parameter values of the element, keyed by parameter name;
    ///     <see langword="null" /> = the element has no host wall, no wall type or no value. Returns an
    ///     empty dictionary when no parameter names are requested.
    /// </summary>
    public IReadOnlyDictionary<string, string?> WallTypeParameterValues(
        Document document,
        FamilyInstance element,
        IEnumerable<string> parameterNames)
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);

        var wallType = ResolveHostWallType(document, element);
        if (wallType is not null)
        {
            foreach (var name in parameterNames)
                values[name] = ParameterText(wallType.FindParameter(name));
        }

        return values;
    }

    /// <summary>
    ///     The adjacent rooms of the door with the room name and the requested parameter values: the
    ///     host document's FromRoom/ToRoom first, then — on a side without a host room — the room of a
    ///     loaded linked model. The same room on both sides is listed once. Rooms are read only when a
    ///     rule reads them; the parameter name list may be empty when the rules check the room name alone.
    /// </summary>
    public IReadOnlyList<PurposeRoom> ReadRooms(
        FamilyInstance element,
        IReadOnlyCollection<string> parameterNames,
        string roomNameParameterName,
        bool readRooms,
        LinkedRoomResolver linkedRooms)
    {
        if (!readRooms) return Array.Empty<PurposeRoom>();

        var hostRooms = AdjacentRooms(element);
        var rooms = new List<PurposeRoom>(hostRooms.Count + 1);
        foreach (var room in hostRooms)
            rooms.Add(CreateRoom(room, parameterNames, roomNameParameterName));

        foreach (var linked in linkedRooms.FindRooms(element, hostRooms))
            rooms.Add(CreateRoom(linked.Room, parameterNames, roomNameParameterName, linked.SourceName));

        return rooms;
    }

    /// <summary>
    ///     The purpose room of a Revit room: its name (the configured name parameter first, the built-in
    ///     Revit name as the fallback), the requested parameter values and the linked model the room
    ///     belongs to (<see langword="null" /> for a room of the host document).
    /// </summary>
    private static PurposeRoom CreateRoom(
        Room room,
        IReadOnlyCollection<string> parameterNames,
        string roomNameParameterName,
        string? source = null)
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var name in parameterNames)
            values[name] = ParameterText(room.FindParameter(name));

        return new PurposeRoom(ReadRoomName(room, roomNameParameterName), values, source);
    }

    /// <summary>
    ///     Lists the names of instance text/integer parameters available in the document: the
    ///     project/shared parameters bound to instances plus the instance parameters gathered from
    ///     model instances. The combos suggest them; the fields stay editable for type parameters
    ///     like «Код по классификатору».
    /// </summary>
    public IReadOnlyList<string> ListParameterNames(Document document)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (definition, binding) in document.ParameterBindings.EnumerateEntries())
        {
            // The fill writes instance parameters only: a type-bound parameter would change every
            // instance of the type, so it never belongs in the target list.
            if (binding is not InstanceBinding) continue;
            if (definition is null || string.IsNullOrWhiteSpace(definition.Name)) continue;
            if (!IsTextOrInteger(definition.GetDataType())) continue;

            names.Add(definition.Name);
        }

        foreach (var element in ResolveModelInstances(document))
        {
            foreach (var parameter in element.GetOrderedParameters())
            {
                if (parameter.Definition is null || string.IsNullOrWhiteSpace(parameter.Definition.Name)) continue;
                if (parameter.StorageType is not (StorageType.String or StorageType.Integer)) continue;

                names.Add(parameter.Definition.Name);
            }
        }

        return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static IReadOnlyList<FamilyInstance> ListInstances(Document document, BuiltInCategory category) =>
        document.CollectElements()
            .OfClass<FamilyInstance>()
            .OfCategories(category)
            .ToElements()
            .Cast<FamilyInstance>()
            .ToList();

    /// <summary>
    ///     The host wall's type element, or null when the element has no host wall or its type id is
    ///     unresolvable. Best-effort: the host chain of a broken door counts as «no wall».
    /// </summary>
    private static ElementType? ResolveHostWallType(Document document, FamilyInstance element)
    {
        try
        {
            if (element.Host is not Wall) return null;

            var typeId = element.Host.GetTypeId();
            // Negative ids on Revit 2022/2023 come from long ids truncated to int32: resolving them
            // throws, so they count as «no wall type» (see the AGENTS.md gotcha).
            if (typeId == ElementId.InvalidElementId || typeId.ToLong() <= 0) return null;

            return typeId.ToElement<ElementType>(document);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    ///     The rooms on both sides of the door in its own document. FromRoom/ToRoom throw for doors that
    ///     are not room-bounding; such a side counts as «no room». Rooms of a linked model are never
    ///     returned by them — <see cref="LinkedRoomResolver" /> looks those up separately.
    /// </summary>
    private static List<Room> AdjacentRooms(FamilyInstance element)
    {
        var rooms = new List<Room>();
        AddRoom(rooms, element, static instance => instance.FromRoom);
        AddRoom(rooms, element, static instance => instance.ToRoom);
        return rooms;
    }

    /// <summary>
    ///     The room name: the configured name parameter's value first, the built-in Revit room name as
    ///     the fallback; <see langword="null" /> when it cannot be read.
    /// </summary>
    private static string? ReadRoomName(Room room, string parameterName)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(parameterName))
            {
                var configuredName = ParameterText(room.FindParameter(parameterName));
                if (!string.IsNullOrWhiteSpace(configuredName)) return configuredName;
            }

            return room.Name;
        }
        catch
        {
            return null;
        }
    }

    private static void AddRoom(List<Room> rooms, FamilyInstance element, Func<FamilyInstance, Room> roomOf)
    {
        try
        {
            var room = roomOf(element);
            if (room is not null && !rooms.Contains(room)) rooms.Add(room);
        }
        catch
        {
            // Best-effort: a side without readable room data is treated as «no room».
        }
    }

    /// <summary>
    ///     The parameter's value as text: the raw string for text parameters, the formatted value
    ///     for numbers; <see langword="null" /> when the parameter is missing or has no value.
    /// </summary>
    private static string? ParameterText(Parameter? parameter)
    {
        if (parameter is null || !parameter.HasValue) return null;

        switch (parameter.StorageType)
        {
            case StorageType.String:
                return parameter.AsString();
            case StorageType.Double:
            case StorageType.Integer:
                return parameter.AsValueString();
            default:
                return null;
        }
    }

    private static bool IsTextOrInteger(ForgeTypeId dataType) =>
        dataType == SpecTypeId.String.Text
        || dataType == SpecTypeId.String.MultilineText
        || dataType == SpecTypeId.Int.Integer;

    private static IReadOnlyList<Element> ResolveModelInstances(Document document)
    {
        var modelCategoryIds = document.Settings.Categories
            .EnumerateValues()
            .Where(category => category.CategoryType == CategoryType.Model)
            .Select(category => category.Id)
            .ToList();

        if (modelCategoryIds.Count == 0) return Array.Empty<Element>();

        return document.CollectElements()
            .WherePasses(new ElementMulticategoryFilter(modelCategoryIds))
            .Instances()
            .ToElements()
            .ToList();
    }
}
