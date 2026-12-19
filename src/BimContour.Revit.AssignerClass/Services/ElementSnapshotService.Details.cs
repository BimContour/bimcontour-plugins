using System.Globalization;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     The detail half of the snapshot: what the element's geometry, the materials assigned to its
///     solid faces and the type's compound structure say about it. The family and type names are the
///     identifiers the author filled in; the geometry and the face materials show what the element
///     physically is in this model. Every read is best-effort: an unreadable value degrades to an
///     empty value instead of failing the snapshot.
/// </summary>
public sealed partial class ElementSnapshotService
{
    /// <summary>How many compound structure layers the structure summary lists.</summary>
    private const int MaxStructureLayers = 6;

    /// <summary>The nesting depth the geometry unwrap follows; deeper instances are not read.</summary>
    private const int MaxGeometryDepth = 6;

    /// <summary>The smallest solid volume treated as a body; smaller ones are tessellation noise.</summary>
    private const double MinimumSolidVolume = 1e-9;

    /// <summary>
    ///     The smallest dimension reported as a thickness. Smaller values are bounding box noise of
    ///     a flattened element rather than the thickness of a plate or a profile.
    /// </summary>
    private const double MinimumThicknessMillimeters = 0.5;

    /// <summary>The type parameter that names the material on the families that carry one.</summary>
    private const string MaterialParameterName = "Материал";

    /// <summary>
    ///     The geometry summary: the solid volume, the face count, the smallest dimension (the
    ///     thickness of a plate, a lining or a profile) and the materials assigned to the solid faces,
    ///     for example «объём 0.39 м³; граней 6; толщина 64 мм; материалы граней: Стекло». A
    ///     curve-based element without solids reports its length instead.
    /// </summary>
    /// <param name="element">The element whose geometry is read.</param>
    /// <param name="typeElement">The element's type, or <see langword="null" /> when it is not resolved.</param>
    /// <param name="box">The element's bounding box, or <see langword="null" /> when it has none.</param>
    /// <returns>The summary, or <see langword="null" /> when nothing could be read.</returns>
    private static string? FormatGeometry(Element element, ElementType? typeElement, BoundingBoxXYZ? box)
    {
        try
        {
            var parts = new List<string>(6);
            var solids = ReadElementSolids(element);

            if (solids.Count > 0)
                AddSolidSummary(parts, solids, element.Document);
            else
                AddLineSummary(parts, element);

            var thicknessMillimeters = ReadThicknessMillimeters(element, typeElement, box);
            if (thicknessMillimeters >= MinimumThicknessMillimeters)
            {
                var thickness = thicknessMillimeters.ToString("0.#", CultureInfo.InvariantCulture);
                parts.Add("толщина " + thickness + " мм");
            }

            return parts.Count == 0 ? null : string.Join("; ", parts);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     The structure summary of the type's compound structure: the layer function in Russian, the
    ///     material and the thickness in millimeters, for example
    ///     «Несущий:Бетон 250 мм; Отделка1:Штукатурка 20 мм». At most
    ///     <see cref="MaxStructureLayers" /> layers are listed; the total thickness of all layers
    ///     closes the list.
    /// </summary>
    /// <param name="typeElement">The element's type, or <see langword="null" /> when it is not resolved.</param>
    /// <returns>The summary, or <see langword="null" /> for a type without a compound structure.</returns>
    private static string? FormatStructure(ElementType? typeElement)
    {
        if (typeElement is null) return null;

        try
        {
            var layers = ReadCompoundLayers(typeElement);
            if (layers is null || layers.Count == 0) return null;

            var document = typeElement.Document;
            var parts = new List<string>(Math.Min(layers.Count, MaxStructureLayers) + 2);
            var totalMillimeters = 0.0;

            foreach (var layer in layers)
            {
                var layerMillimeters = layer.Width.ToMillimeters();
                totalMillimeters += layerMillimeters;
                if (parts.Count >= MaxStructureLayers) continue;

                var width = layerMillimeters.ToString("0.#", CultureInfo.InvariantCulture);
                var materialName = ReadMaterialName(document, layer.MaterialId);
                var function = FormatLayerFunction(layer.Function);
                parts.Add(string.IsNullOrWhiteSpace(materialName)
                    ? function + " " + width + " мм"
                    : function + ":" + materialName + " " + width + " мм");
            }

            if (layers.Count > MaxStructureLayers) parts.Add("…");
            if (layers.Count > 1)
            {
                var total = totalMillimeters.ToString("0.#", CultureInfo.InvariantCulture);
                parts.Add("всего " + total + " мм");
            }

            return string.Join("; ", parts);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     The unique names of the materials assigned to the element's solid faces, with the nested
    ///     <see cref="GeometryInstance" /> geometry unpacked. This is the assignment the faces carry
    ///     in this model, which <c>GetMaterialIds</c> does not report for every family (a curtain
    ///     panel's glass is one). The list is capped at <see cref="MaxMaterialNames" /> names.
    /// </summary>
    /// <param name="element">The element whose face materials are read.</param>
    /// <returns>The material names in the order they were met; empty when geometry is unreadable.</returns>
    private static IReadOnlyList<string> ReadGeometryMaterialNames(Element element)
    {
        var names = new List<string>(MaxMaterialNames);

        try
        {
            var document = element.Document;
            foreach (var solid in ReadElementSolids(element))
            {
                CollectFaceMaterialNames(solid, document, names);
                if (names.Count >= MaxMaterialNames) break;
            }
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }

        return names;
    }

    /// <summary>
    ///     The material names the type itself carries: the material ids of its geometry and painted
    ///     faces, the value of the type's «Материал» parameter and the materials of the compound
    ///     structure layers. Together they identify what the type is made of when the element's own
    ///     material ids stay empty. The list is capped at <see cref="MaxMaterialNames" /> names.
    /// </summary>
    /// <param name="typeElement">The element's type, or <see langword="null" /> when it is not resolved.</param>
    /// <returns>The material names in the order they were met; empty for a type without materials.</returns>
    private static IReadOnlyList<string> ReadTypeMaterialNames(ElementType? typeElement)
    {
        if (typeElement is null) return Array.Empty<string>();

        var names = new List<string>(MaxMaterialNames);

        try
        {
            var document = typeElement.Document;

            // true — the materials the Paint tool assigns to faces, false — the materials the
            // geometry and the compound structure layers carry.
            CollectTypeMaterialIdNames(typeElement, true, document, names);
            CollectTypeMaterialIdNames(typeElement, false, document, names);

            var parameter = typeElement.FindParameter(MaterialParameterName);
            if (parameter is not null && parameter.StorageType == StorageType.String)
                AddMaterialName(names, parameter.AsString());

            CollectLayerMaterialNames(typeElement, document, names);
        }
        catch (Exception)
        {
            // The type-level materials are optional context: the names read before the failure are kept.
        }

        return names;
    }

    /// <summary>
    ///     The roles the type's compound structure plays: whether it has finishing layers and whether
    ///     it has a load-bearing one. A build-up of finishing layers only marks a finish element built
    ///     as a wall, a floor or a ceiling; a type without a compound structure has neither role.
    /// </summary>
    /// <param name="typeElement">The element's type, or <see langword="null" /> when it is not resolved.</param>
    /// <returns>The finishing and the structural layer flags.</returns>
    private static (bool HasFinishing, bool HasStructural) ReadLayerRoles(ElementType? typeElement)
    {
        var layers = ReadCompoundLayers(typeElement);
        if (layers is null) return (false, false);

        var hasFinishing = false;
        var hasStructural = false;

        foreach (var layer in layers)
        {
            switch (layer.Function)
            {
                case MaterialFunctionAssignment.Finish1:
                case MaterialFunctionAssignment.Finish2:
                    hasFinishing = true;
                    break;
                case MaterialFunctionAssignment.Structure:
                    hasStructural = true;
                    break;
            }
        }

        return (hasFinishing, hasStructural);
    }

    /// <summary>
    ///     The element thickness in millimeters: the wall width, the total width of the type's
    ///     compound structure layers or — for elements with neither — the smallest dimension of the
    ///     bounding box (the thickness of a panel, a plate or a profile).
    /// </summary>
    /// <param name="element">The element whose thickness is read.</param>
    /// <param name="typeElement">The element's type, or <see langword="null" /> when it is not resolved.</param>
    /// <param name="box">The element's bounding box, or <see langword="null" /> when it has none.</param>
    /// <returns>The thickness in millimeters, or zero when nothing could be measured.</returns>
    private static double ReadThicknessMillimeters(
        Element element,
        ElementType? typeElement,
        BoundingBoxXYZ? box)
    {
        if (element is Wall wall)
        {
            try
            {
                var wallMillimeters = wall.Width.ToMillimeters();
                if (wallMillimeters > 0) return wallMillimeters;
            }
            catch (Exception)
            {
                // A wall whose width is not readable falls back to the layers and then to the box.
            }
        }

        var layerMillimeters = ReadLayerThicknessMillimeters(typeElement);
        if (layerMillimeters > 0) return layerMillimeters;

        return ReadBoxThicknessMillimeters(box);
    }

    /// <summary>
    ///     The facts the Core exclusion rules judge a type by: the identifiers from the descriptor,
    ///     whether the element has a location and a bounding box, and the roles and the thickness of
    ///     the type's layers. The rules are decided once per type, from its representative instance.
    /// </summary>
    /// <param name="document">The document that owns the element.</param>
    /// <param name="element">The type's representative instance.</param>
    /// <param name="type">The type-level data of the element's type.</param>
    /// <param name="descriptor">The descriptor already read for the instance.</param>
    /// <returns>The facts for <see cref="ElementExclusionRules.Evaluate" />.</returns>
    private static ElementExclusionFacts BuildExclusionFacts(
        Document document,
        Element element,
        TypeInfo type,
        ElementDescriptor descriptor)
    {
        var category = element.Category;
        var typeElement = type.ElementType ?? ResolveElementType(document, element);
        var box = ReadBoundingBox(element);
        var (hasFinishingLayers, hasStructuralLayers) = ReadLayerRoles(typeElement);

        return new ElementExclusionFacts(
            CategoryKey(category),
            category?.Name ?? string.Empty,
            element.GetType().Name,
            descriptor.FamilyName,
            descriptor.TypeName,
            descriptor.ElementName,
            descriptor.CurrentTypeCode,
            HasLocation(element),
            box is not null,
            hasFinishingLayers,
            hasStructuralLayers,
            ReadThicknessMillimeters(element, typeElement, box));
    }

    /// <summary>
    ///     Adds the volume, the face count and the face materials of the element's solids to the
    ///     summary parts.
    /// </summary>
    private static void AddSolidSummary(List<string> parts, IReadOnlyList<Solid> solids, Document document)
    {
        var volumeCubicMeters = 0.0;
        var faceCount = 0;
        var faceMaterials = new List<string>(MaxMaterialNames);

        foreach (var solid in solids)
        {
            // Some models carry solids with inconsistently oriented faces; Revit reports their
            // volume as negative, and the magnitude is the real volume.
            volumeCubicMeters += Math.Abs(solid.Volume).ToUnit(UnitTypeId.CubicMeters);
            faceCount += solid.Faces.Size;
            CollectFaceMaterialNames(solid, document, faceMaterials);
        }

        var volume = volumeCubicMeters.ToString("0.###", CultureInfo.InvariantCulture);
        parts.Add("объём " + volume + " м³");
        if (solids.Count > 1) parts.Add("солидов " + solids.Count.ToString(CultureInfo.InvariantCulture));
        parts.Add("граней " + faceCount.ToString(CultureInfo.InvariantCulture));

        if (faceMaterials.Count > 0) parts.Add("материалы граней: " + string.Join(", ", faceMaterials));
    }

    /// <summary>
    ///     Adds the length of a curve-based element to the summary parts. A line is the geometry of
    ///     an element whose solids are not readable (an axis, a railing path), so its only dimension
    ///     is the length.
    /// </summary>
    private static void AddLineSummary(List<string> parts, Element element)
    {
        var lengthMeters = ReadLineLengthMeters(element);
        if (lengthMeters is null) return;

        parts.Add("линия");
        parts.Add("длина " + lengthMeters.Value.ToString("0.00", CultureInfo.InvariantCulture) + " м");
    }

    /// <summary>
    ///     The length of a curve-based element in meters, or <see langword="null" /> for an element
    ///     with a point location or an unreadable curve.
    /// </summary>
    private static double? ReadLineLengthMeters(Element element)
    {
        try
        {
            if (element.Location is not LocationCurve location) return null;

            var length = location.Curve.Length;
            if (length <= 0) return null;
            return length.ToMeters();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     The element's solid bodies: the solids of its geometry with the nested
    ///     <see cref="GeometryInstance" /> geometry unpacked. Solids without faces or volume are
    ///     dropped — they cannot describe the element.
    /// </summary>
    private static IReadOnlyList<Solid> ReadElementSolids(Element element)
    {
        var solids = new List<Solid>();

        try
        {
            var geometry = element.get_Geometry(CreateGeometryOptions());
            CollectSolids(geometry, solids, 0);
        }
        catch (Exception)
        {
            // Geometry is optional context: the element's identifiers are still read without it.
        }

        return solids;
    }

    private static Options CreateGeometryOptions() => new()
    {
        DetailLevel = ViewDetailLevel.Fine,
        ComputeReferences = false,
        IncludeNonVisibleObjects = false
    };

    private static void CollectSolids(GeometryElement? geometry, List<Solid> solids, int depth)
    {
        if (geometry is null || depth > MaxGeometryDepth) return;

        foreach (var geometryObject in geometry)
        {
            switch (geometryObject)
            {
                case Solid solid when solid.Faces.Size > 0 && Math.Abs(solid.Volume) > MinimumSolidVolume:
                    solids.Add(solid);
                    break;
                case GeometryInstance instance:
                    CollectSolids(instance.GetInstanceGeometry(), solids, depth + 1);
                    break;
            }
        }
    }

    /// <summary>
    ///     Collects the material names assigned to the faces of one solid, skipping duplicates and
    ///     invalid material ids. The caller caps the list.
    /// </summary>
    private static void CollectFaceMaterialNames(Solid solid, Document document, List<string> names)
    {
        if (names.Count >= MaxMaterialNames) return;

        try
        {
            foreach (Face face in solid.Faces)
            {
                if (names.Count >= MaxMaterialNames) break;
                AddMaterialName(names, ReadMaterialName(document, face.MaterialElementId));
            }
        }
        catch (Exception)
        {
            // A face whose material cannot be read adds nothing; the other faces still count.
        }
    }

    /// <summary>Collects the names of the material ids the type reports for one paint mode.</summary>
    private static void CollectTypeMaterialIdNames(
        ElementType typeElement,
        bool paintMaterials,
        Document document,
        List<string> names)
    {
        if (names.Count >= MaxMaterialNames) return;

        ICollection<ElementId> materialIds;
        try
        {
            materialIds = typeElement.GetMaterialIds(paintMaterials);
        }
        catch (Exception)
        {
            // Some types and API versions do not report material ids; the other sources still count.
            return;
        }

        foreach (var materialId in materialIds)
        {
            if (names.Count >= MaxMaterialNames) break;
            AddMaterialName(names, ReadMaterialName(document, materialId));
        }
    }

    /// <summary>Collects the names of the materials assigned to the type's compound structure layers.</summary>
    private static void CollectLayerMaterialNames(
        ElementType typeElement,
        Document document,
        List<string> names)
    {
        var layers = ReadCompoundLayers(typeElement);
        if (layers is null) return;

        foreach (var layer in layers)
        {
            if (names.Count >= MaxMaterialNames) break;
            AddMaterialName(names, ReadMaterialName(document, layer.MaterialId));
        }
    }

    /// <summary>
    ///     The layers of the type's compound structure, in exterior-to-interior (or top-to-bottom)
    ///     order. A type without a compound structure — a curtain wall type, a family symbol — yields
    ///     <see langword="null" />.
    /// </summary>
    private static IList<CompoundStructureLayer>? ReadCompoundLayers(ElementType? typeElement)
    {
        try
        {
            if (typeElement is not HostObjAttributes attributes) return null;

            var structure = attributes.GetCompoundStructure();
            return structure?.GetLayers();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     The total width of the type's compound structure layers in millimeters, or zero without
    ///     layers.
    /// </summary>
    private static double ReadLayerThicknessMillimeters(ElementType? typeElement)
    {
        var layers = ReadCompoundLayers(typeElement);
        if (layers is null) return 0;

        var totalMillimeters = 0.0;
        foreach (var layer in layers) totalMillimeters += layer.Width.ToMillimeters();
        return totalMillimeters;
    }

    /// <summary>The smallest dimension of the box in millimeters, or zero without a box.</summary>
    private static double ReadBoxThicknessMillimeters(BoundingBoxXYZ? box)
    {
        if (box is null) return 0;

        var length = Math.Abs(box.Max.X - box.Min.X);
        var width = Math.Abs(box.Max.Y - box.Min.Y);
        var height = Math.Abs(box.Max.Z - box.Min.Z);
        return Math.Min(length, Math.Min(width, height)).ToMillimeters();
    }

    /// <summary>
    ///     The Russian name of a layer function; the functions without a translation keep their enum
    ///     name.
    /// </summary>
    private static string FormatLayerFunction(MaterialFunctionAssignment function) => function switch
    {
        MaterialFunctionAssignment.Structure => "Несущий",
        MaterialFunctionAssignment.Substrate => "Основание",
        MaterialFunctionAssignment.Insulation => "Утепление",
        MaterialFunctionAssignment.Finish1 => "Отделка1",
        MaterialFunctionAssignment.Finish2 => "Отделка2",
        MaterialFunctionAssignment.Membrane => "Мембрана",
        _ => function.ToString()
    };

    /// <summary>
    ///     The name of a material by its id; a missing, invalid or unresolvable material yields
    ///     <see langword="null" />. Negative ids (Revit 2022/2023 long ids truncated to int32) are
    ///     not resolved.
    /// </summary>
    private static string? ReadMaterialName(Document document, ElementId materialId)
    {
        try
        {
            if (materialId is null || materialId.ToLong() <= 0) return null;

            return materialId.ToElement<Material>(document)?.Name;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Adds a material name once, in the order it was first met.</summary>
    private static void AddMaterialName(List<string> names, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        if (names.Any(existing => string.Equals(existing, name, StringComparison.Ordinal))) return;

        names.Add(name!);
    }

    /// <summary>
    ///     The element's type element. A type id that cannot be resolved — including a negative id
    ///     (Revit 2022/2023 long ids truncated to int32) — yields <see langword="null" />.
    /// </summary>
    private static ElementType? ResolveElementType(Document document, Element element)
    {
        try
        {
            var typeId = element.GetTypeId();
            if (typeId.ToLong() <= 0) return null;

            return typeId.ToElement<ElementType>(document);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Whether the element has a location; a location that cannot be read counts as absent.</summary>
    private static bool HasLocation(Element element)
    {
        try
        {
            return element.Location is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
