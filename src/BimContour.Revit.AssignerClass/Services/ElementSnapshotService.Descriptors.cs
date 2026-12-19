using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     The per-element half of the snapshot pass: reads one descriptor field by field, caching the
///     type, material and level lookups. Optional fields that cannot be read leave an empty value
///     instead of skipping the whole element.
/// </summary>
public sealed partial class ElementSnapshotService
{
    private const int MaxMaterialNames = 8;
    private const string SystemFamilyName = "Системное семейство";
    private const string NoDimensions = "—";

    /// <summary>
    ///     Reads one type's descriptor from its first collected instance: the type-level values, the
    ///     material and level names and the spatial context. The instance's own id goes first into the
    ///     type's instance list, so this instance is the one a type-level run sends to the AI.
    /// </summary>
    private static ElementDescriptor BuildDescriptor(
        Document document,
        Element element,
        TypeInfo type,
        Dictionary<long, string?> materialNames,
        Dictionary<long, LevelInfo?> levels)
    {
        var elementId = element.Id.ToLong();
        var category = element.Category;
        var level = ResolveLevel(document, element, levels);
        var box = ReadBoundingBox(element);
        var typeElement = type.ElementType;

        return new ElementDescriptor(
            elementId,
            type.UniqueId,
            CategoryKey(category),
            category?.Name ?? string.Empty,
            type.FamilyName,
            type.TypeName,
            type.CurrentCode,
            ReadMaterialNames(document, element, materialNames),
            level?.Name,
            FormatBoundingBox(box),
            ResolveHostName(element),
            ReadElementName(element),
            type.ElementId,
            ResolveRoomNames(document, element, box),
            FormatElevation(box, level),
            ResolveNeighbours(document, element, box),
            FormatGeometry(element, typeElement, box),
            FormatStructure(typeElement));
    }

    /// <summary>
    ///     Reads the element's own name. A name that cannot be read degrades to null: the element is
    ///     still classified by its other fields instead of being skipped.
    /// </summary>
    private static string? ReadElementName(Element element)
    {
        try
        {
            return element.Name;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Reads the type's name; an unreadable name degrades to an empty string.</summary>
    private static string ReadTypeName(Element typeElement)
    {
        try
        {
            return typeElement.Name ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>
    ///     The type-level data of one element type. The type's unique id is the stable key the table,
    ///     the classification units and the write planner group by; the family/type names, the current
    ///     code and whether the type carries a writable code parameter are read once per type, not once
    ///     per element.
    /// </summary>
    private static TypeInfo? ResolveTypeInfo(
        Document document,
        Element element,
        string parameterName,
        Dictionary<long, TypeInfo?> cache)
    {
        var typeId = element.GetTypeId();
        if (typeId == ElementId.InvalidElementId) return null;

        var key = typeId.ToLong();
        if (cache.TryGetValue(key, out var cached)) return cached;

        TypeInfo? info = null;

        // Negative ids on Revit 2022/2023 come from long ids truncated to int32: resolving them
        // throws, so they count as «no type» (see the AGENTS.md gotcha).
        if (key > 0)
        {
            var typeElement = typeId.ToElement<ElementType>(document);
            if (typeElement is not null)
            {
                var (code, hasCodeParameter) = ReadTypeCodeState(typeElement, parameterName);
                var familyName = typeElement.FamilyName;
                info = new TypeInfo(
                    typeElement.UniqueId,
                    key,
                    string.IsNullOrWhiteSpace(familyName) ? SystemFamilyName : familyName!,
                    ReadTypeName(typeElement),
                    code,
                    hasCodeParameter,
                    typeElement);
            }
        }

        cache[key] = info;
        return info;
    }

    /// <summary>
    ///     Reads the code parameter from the type itself: the assigned code is a type parameter, so an
    ///     instance parameter of the same name is deliberately ignored. The second value says whether
    ///     the type carries a writable text parameter at all — a type without one can never receive a
    ///     code, so the collection leaves it out instead of producing rows that fail the write.
    /// </summary>
    private static (string? Code, bool HasParameter) ReadTypeCodeState(
        Element typeElement,
        string parameterName)
    {
        if (string.IsNullOrWhiteSpace(parameterName)) return (null, false);

        try
        {
            var parameter = typeElement.FindParameter(parameterName);
            if (parameter is null || parameter.IsReadOnly || parameter.StorageType != StorageType.String)
                return (null, false);

            var value = parameter.AsString()?.Trim();
            return (string.IsNullOrEmpty(value) ? null : value, true);
        }
        catch (Exception)
        {
            return (null, false);
        }
    }

    /// <summary>
    ///     The category key the position filter compares against the position categories. A category
    ///     without a built-in id (<see cref="BuiltInCategory.INVALID" />) falls back to its display
    ///     name, which never equals a <c>BuiltInCategory</c> name: such elements pass the filter only
    ///     through a wildcard position (one with no allowed categories).
    /// </summary>
    private static string CategoryKey(Category? category)
    {
        if (category is null) return string.Empty;

#if REVIT2023_OR_GREATER
        var builtInCategory = category.BuiltInCategory;
#else
        // Category.BuiltInCategory was added in Revit 2023; on 2022 the category id itself is the
        // enum value.
        var builtInCategory = (BuiltInCategory)category.Id.IntegerValue;
#endif

        return builtInCategory == BuiltInCategory.INVALID
            ? category.Name ?? string.Empty
            : builtInCategory.ToString();
    }

    /// <summary>
    ///     The material names the element carries: its own non-paint material ids, the materials
    ///     assigned to its solid faces and the type-level materials. The face materials are what the
    ///     element is physically made of when <c>GetMaterialIds</c> reports nothing — a curtain
    ///     panel's glass is one. The list is capped at <see cref="MaxMaterialNames" /> names.
    /// </summary>
    private static IReadOnlyList<string> ReadMaterialNames(
        Document document,
        Element element,
        Dictionary<long, string?> cache)
    {
        var names = new List<string>(MaxMaterialNames);

        ICollection<ElementId> materialIds;
        try
        {
            materialIds = element.GetMaterialIds(false);
        }
        catch (Exception)
        {
            // Materials are optional context; an element without readable materials is still valid.
            materialIds = Array.Empty<ElementId>();
        }

        foreach (var materialId in materialIds)
        {
            if (names.Count >= MaxMaterialNames) break;

            var key = materialId.ToLong();
            if (!cache.TryGetValue(key, out var name))
            {
                name = materialId.ToElement<Material>(document)?.Name;
                cache[key] = name;
            }

            AddMaterialName(names, name);
        }

        foreach (var name in ReadGeometryMaterialNames(element))
        {
            if (names.Count >= MaxMaterialNames) break;
            AddMaterialName(names, name);
        }

        foreach (var name in ReadTypeMaterialNames(ResolveElementType(document, element)))
        {
            if (names.Count >= MaxMaterialNames) break;
            AddMaterialName(names, name);
        }

        return names;
    }

    /// <summary>
    ///     The level an element belongs to, with its name and elevation. The elevation lets the prompt
    ///     express where the element sits vertically without absolute coordinates; the elements without
    ///     a level get <see langword="null" />.
    /// </summary>
    private static LevelInfo? ResolveLevel(
        Document document,
        Element element,
        Dictionary<long, LevelInfo?> cache)
    {
        try
        {
            // Element.LevelId exists in every supported version (2014+); elements without a level
            // association return InvalidElementId.
            var levelId = element.LevelId;
            if (levelId == ElementId.InvalidElementId) return null;

            var key = levelId.ToLong();
            if (cache.TryGetValue(key, out var cached)) return cached;

            // Negative ids on Revit 2022/2023 come from long ids truncated to int32: resolving them
            // throws, so they count as «no level» (see the AGENTS.md gotcha).
            if (key <= 0)
            {
                cache[key] = null;
                return null;
            }

            LevelInfo? info = null;
            var level = levelId.ToElement<Level>(document);
            if (level is not null) info = new LevelInfo(level.Name, level.Elevation);

            cache[key] = info;
            return info;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Reads the element's bounding box; an unreadable box degrades to <see langword="null" />.</summary>
    private static BoundingBoxXYZ? ReadBoundingBox(Element element)
    {
        try
        {
            return element.get_BoundingBox(null);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string FormatBoundingBox(BoundingBoxXYZ? box)
    {
        if (box is null) return NoDimensions;

        var length = Math.Abs(box.Max.X - box.Min.X).ToMeters();
        var width = Math.Abs(box.Max.Y - box.Min.Y).ToMeters();
        var height = Math.Abs(box.Max.Z - box.Min.Z).ToMeters();
        return $"{length:0.00}×{width:0.00}×{height:0.00} м";
    }

    private static string? ResolveHostName(Element element)
    {
        try
        {
            // FamilyInstance.Host is available in every supported version; null when the instance
            // is not hosted.
            return element is FamilyInstance instance ? instance.Host?.Name : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private sealed class TypeInfo
    {
        public TypeInfo(
            string uniqueId,
            long elementId,
            string familyName,
            string typeName,
            string? currentCode,
            bool hasCodeParameter,
            ElementType? elementType)
        {
            UniqueId = uniqueId;
            ElementId = elementId;
            FamilyName = familyName;
            TypeName = typeName;
            CurrentCode = currentCode;
            HasCodeParameter = hasCodeParameter;
            ElementType = elementType;
        }

        public string UniqueId { get; }

        public long ElementId { get; }
        public string FamilyName { get; }
        public string TypeName { get; }
        public string? CurrentCode { get; }

        /// <summary>Whether the type carries a writable text parameter for the code.</summary>
        public bool HasCodeParameter { get; }

        /// <summary>
        ///     The type element itself, loaded once per type, or <see langword="null" /> when the type
        ///     id cannot be resolved. The geometry, material and layer reads of the descriptor start
        ///     from it.
        /// </summary>
        public ElementType? ElementType { get; }
    }

    /// <summary>The level of an element: its name and elevation in internal units.</summary>
    private sealed class LevelInfo
    {
        public LevelInfo(string? name, double elevation)
        {
            Name = name;
            Elevation = elevation;
        }

        public string? Name { get; }

        public double Elevation { get; }
    }
}
