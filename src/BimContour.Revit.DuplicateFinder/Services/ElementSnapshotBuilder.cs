using BimContour.Revit.DuplicateFinder.Core.Detection;
using BimContour.Revit.DuplicateFinder.Core.Geometry;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.DuplicateFinder.Services;

/// <summary>
///     Builds the detector's <see cref="ElementSnapshot" /> from a Revit element of any category. Every
///     read is best-effort: an unreadable property degrades to an empty value and is logged at debug
///     level, so one broken element never fails the whole run.
/// </summary>
public sealed class ElementSnapshotBuilder
{
    private readonly ILogger<ElementSnapshotBuilder> _logger;

    /// <summary>Creates the builder.</summary>
    /// <param name="logger">The logger of unreadable elements and fields.</param>
    public ElementSnapshotBuilder(ILogger<ElementSnapshotBuilder> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Reads the identity, the category, the display fields, the geometry box, the host (for the
    ///     «одна основа» rule), the parent (for a shared nested component) and the classification code
    ///     of one element. Never throws on a Revit read: an element whose fields cannot be read still
    ///     produces a snapshot with empty values.
    /// </summary>
    /// <param name="document">The document the element belongs to.</param>
    /// <param name="element">The element to describe.</param>
    /// <param name="codeParameterName">
    ///     The classification code parameter name; read from the element type first (the schedules are
    ///     built by the type parameter), then from the instance as a fallback.
    /// </param>
    public ElementSnapshot Build(Document document, Element element, string codeParameterName)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (element is null) throw new ArgumentNullException(nameof(element));

        var instance = element as FamilyInstance;
        var typeElement = ReadTypeElement(document, element);
        var (hostId, hostName) = ReadHost(instance);

        return new ElementSnapshot(
            ReadElementId(element),
            ReadUniqueId(element),
            ReadCategoryId(element),
            ReadCategoryName(element),
            ReadLevelName(document, element),
            ReadFamilyName(instance, element),
            ReadTypeName(instance, typeElement, element),
            ReadMark(element, typeElement),
            hostId,
            hostName,
            ReadBounds(element),
            ReadSuperComponentId(instance),
            ReadClassificationCode(element, typeElement, codeParameterName),
            ReadAxis(instance));
    }

    /// <summary>
    ///     The location axis of a linear family instance (a beam, a column, a pipe). Only a bound straight
    ///     location curve is an axis: a curved element and an element placed by point take no part in the
    ///     axis rule.
    /// </summary>
    private Axis3 ReadAxis(FamilyInstance? instance)
    {
        if (instance is null) return default;

        try
        {
            if (instance.Location is not LocationCurve locationCurve) return default;
            if (locationCurve.Curve is not Line line) return default;
            if (!line.IsBound) return default;

            return new Axis3(ToPoint3(line.GetEndPoint(0)), ToPoint3(line.GetEndPoint(1)));
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "ось", instance);
            return default;
        }
    }

    /// <summary>
    ///     The element type behind <see cref="Element.GetTypeId" />: the family symbol of a family
    ///     instance, the type of a system element. A non-positive type id (Revit 2022/2023 report large
    ///     ids as negative) cannot address the type element and reads as no type.
    /// </summary>
    private Element? ReadTypeElement(Document document, Element element)
    {
        try
        {
            var typeId = element.GetTypeId();
            if (typeId is null || typeId.ToLong() <= 0) return null;

            return typeId.ToElementOrDefault<Element>(document);
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "тип", element);
            return null;
        }
    }

    /// <summary>
    ///     The parent element id of a shared nested component; <c>0</c> when the element is not nested.
    ///     A component with the same classification code as its parent is a duplicate schedule record.
    /// </summary>
    private long ReadSuperComponentId(FamilyInstance? instance)
    {
        if (instance is null) return 0;

        try
        {
            var parent = instance.SuperComponent;
            return parent?.Id.ToLong() ?? 0;
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "родителя вложенного элемента", instance);
            return 0;
        }
    }

    /// <summary>
    ///     The classification code of the element: the type parameter first (the schedules are built by
    ///     the type parameter), then the instance parameter. Empty when the parameter is not filled
    ///     either on the type or on the instance.
    /// </summary>
    private string ReadClassificationCode(Element element, Element? typeElement, string codeParameterName)
    {
        if (string.IsNullOrWhiteSpace(codeParameterName)) return string.Empty;

        try
        {
            var name = codeParameterName.Trim();

            var typeValue = typeElement is null ? string.Empty : ReadParameterText(typeElement.LookupParameter(name));
            if (typeValue.Length > 0) return typeValue;

            return ReadParameterText(element.LookupParameter(name));
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "код классификатора", element);
            return string.Empty;
        }
    }

    /// <summary>The element id as a <see cref="long" />; <c>0</c> when it cannot be read.</summary>
    private static long ReadElementId(Element element)
    {
        try
        {
            return element.Id.ToLong();
        }
        catch
        {
            return 0;
        }
    }

    private string ReadUniqueId(Element element)
    {
        try
        {
            return element.UniqueId ?? string.Empty;
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "уникальный Id", element);
            return string.Empty;
        }
    }

    private long ReadCategoryId(Element element)
    {
        try
        {
            return element.Category?.Id.ToLong() ?? 0;
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "категорию", element);
            return 0;
        }
    }

    private string ReadCategoryName(Element element)
    {
        try
        {
            return element.Category?.Name ?? string.Empty;
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "имя категории", element);
            return string.Empty;
        }
    }

    private string ReadLevelName(Document document, Element element)
    {
        try
        {
            var levelId = element.LevelId;
            if (levelId is null || levelId.ToLong() <= 0) return string.Empty;

            return levelId.ToElement<Level>(document)?.Name ?? string.Empty;
        }
        catch (Exception exception)
        {
            // A level that cannot be resolved is left empty: the level column is informational.
            LogReadFailure(exception, "уровень", element);
            return string.Empty;
        }
    }

    private string ReadFamilyName(FamilyInstance? instance, Element element)
    {
        try
        {
            return instance?.Symbol?.Family?.Name ?? string.Empty;
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "семейство", element);
            return string.Empty;
        }
    }

    /// <summary>
    ///     The type name of the element: the family symbol name of a family instance, the type element
    ///     name of a system element (a wall type, a floor type).
    /// </summary>
    private string ReadTypeName(FamilyInstance? instance, Element? typeElement, Element element)
    {
        try
        {
            var symbolName = instance?.Symbol?.Name ?? string.Empty;
            if (symbolName.Length > 0) return symbolName;
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "тип", element);
        }

        return typeElement?.Name ?? string.Empty;
    }

    private string ReadMark(Element element, Element? typeElement)
    {
        try
        {
            // «Марка» is usually an instance parameter, but some families keep it on the type only:
            // read the type separately, the instance lookup does not see type parameters.
            var mark = ReadParameterText(element.FindParameter(BuiltInParameter.ALL_MODEL_MARK));
            if (mark.Length > 0) return mark;

            return typeElement is null
                ? string.Empty
                : ReadParameterText(typeElement.FindParameter(BuiltInParameter.ALL_MODEL_MARK));
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "марку", element);
            return string.Empty;
        }
    }

    private static string ReadParameterText(Parameter? parameter)
    {
        if (parameter is null || !parameter.HasValue) return string.Empty;

        return parameter.AsString()?.Trim() ?? string.Empty;
    }

    /// <summary>
    ///     The host of a family instance (the wall of a door, the level of a beam), used by the «одна
    ///     основа» rule; <c>0</c> and an empty name when the element reports no host.
    /// </summary>
    private (long HostId, string HostName) ReadHost(FamilyInstance? instance)
    {
        if (instance is null) return (0, string.Empty);

        try
        {
            var host = instance.Host;
            if (host is null) return (0, string.Empty);

            return (host.Id.ToLong(), host.Name?.Trim() ?? string.Empty);
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "хост-элемент", instance);
            return (0, string.Empty);
        }
    }

    private Bounds3 ReadBounds(Element element)
    {
        var builtInBox = FromBuiltInBox(element);
        if (!builtInBox.IsEmpty) return builtInBox;

        return FromGeometry(element);
    }

    private Bounds3 FromBuiltInBox(Element element)
    {
        try
        {
            var box = element.get_BoundingBox(null);
            return box is null ? Bounds3.Empty : FromRevitBox(box);
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "габарит", element);
            return Bounds3.Empty;
        }
    }

    private Bounds3 FromGeometry(Element element)
    {
        try
        {
            var options = new Options
            {
                ComputeReferences = false,
                IncludeNonVisibleObjects = false,
                DetailLevel = ViewDetailLevel.Fine
            };

            var geometry = element.get_Geometry(options);
            if (geometry is null) return Bounds3.Empty;

            var bounds = Bounds3.Empty;
            CollectSolidPoints(geometry, ref bounds);
            return bounds;
        }
        catch (Exception exception)
        {
            // An element whose solids cannot be read is reported as «без геометрии», not as a failed run.
            LogReadFailure(exception, "геометрию", element);
            return Bounds3.Empty;
        }
    }

    private static void CollectSolidPoints(GeometryElement? geometry, ref Bounds3 bounds)
    {
        if (geometry is null) return;

        foreach (var geometryObject in geometry)
        {
            switch (geometryObject)
            {
                case Solid solid:
                    CollectSolidPoints(solid, ref bounds);
                    break;
                case GeometryInstance instance:
                    // GetInstanceGeometry already returns the geometry moved into the document's
                    // coordinate system, so the instance transform must not be applied twice.
                    CollectSolidPoints(instance.GetInstanceGeometry(), ref bounds);
                    break;
            }
        }
    }

    private static void CollectSolidPoints(Solid solid, ref Bounds3 bounds)
    {
        if (solid.Faces.Size == 0) return;

        foreach (Face face in solid.Faces)
        {
            var mesh = face.Triangulate();
            if (mesh is null) continue;

            foreach (var vertex in mesh.Vertices)
            {
                var point = new Point3(vertex.X, vertex.Y, vertex.Z);
                bounds = bounds.Union(new Bounds3(point, point));
            }
        }
    }

    private static Bounds3 FromRevitBox(BoundingBoxXYZ box) => new(ToPoint3(box.Min), ToPoint3(box.Max));

    private static Point3 ToPoint3(XYZ point) => new(point.X, point.Y, point.Z);

    private void LogReadFailure(Exception exception, string field, Element element) =>
        _logger.LogDebug(
            exception,
            "DuplicateFinder: не удалось прочитать {Field} элемента {ElementId}.",
            field,
            ReadElementId(element));
}
