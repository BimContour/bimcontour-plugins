using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BimContour.Revit.ElementVolume.Core.Materials;
using BimContour.Revit.ElementVolume.Core.Settings;
using BimContour.Revit.ElementVolume.Core.Volume;
using BimContour.Revit.ElementVolume.Localization;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementVolume.Services;

/// <summary>
///     Reads the volume of the selected elements and writes it into the configured parameter.
/// </summary>
/// <remarks>
///     The volume of an element is the sum of its material volumes with the finishing materials
///     excluded: <c>Element.GetMaterialIds(false)</c> gives the materials, and
///     <c>Element.GetMaterialVolume</c> the volume of each one. This is the value the users compare
///     with the sum of the «Марши»/«Площадки» sub-elements in the Tangl export. Revit reports material
///     areas but no material volumes for ramps, so an element without material volumes falls back to
///     the geometric volume of its solids. The calculation runs on the Revit thread without a
///     transaction; the write is one named transaction. The project parameter creation and its binding
///     are described in the parameters part of the class.
/// </remarks>
public sealed partial class ElementVolumeService
{
    /// <summary>The name of the write transaction — the single undo step of the run.</summary>
    public const string WriteTransactionName = "ElementVolume: запись объёма";

    /// <summary>The name of the transaction that binds a created project parameter to the categories.</summary>
    public const string BindingTransactionName = "ElementVolume: привязка параметра";

    /// <summary>How often the calculation reports its progress, in elements.</summary>
    private const int ProgressStep = 200;

    /// <summary>The deepest nested geometry the geometric volume recursion follows.</summary>
    private const int MaxGeometryDepth = 8;

    private readonly ProjectParameterFileService _projectParameterFile;
    private readonly ILogger<ElementVolumeService> _logger;

    /// <summary>Creates the service.</summary>
    public ElementVolumeService(ProjectParameterFileService projectParameterFile, ILogger<ElementVolumeService> logger)
    {
        _projectParameterFile = projectParameterFile;
        _logger = logger;
    }

    /// <summary>
    ///     Lists the model categories that can be bound to a parameter and have at least one element
    ///     in the document, ordered by name. The list is the flattened category tree: subcategories go
    ///     on their own rows with the parent-qualified name («Лестницы: Марши»), because a part of the
    ///     model lives there — stairs runs and landings, for one. Categories that do not allow bound
    ///     parameters are left out: the plugin would not be able to create the parameter for them.
    /// </summary>
    /// <param name="document">The document to read.</param>
    public IReadOnlyList<ElementVolumeCategory> ListCategories(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var modelCategories = EnumerateModelCategories(document)
            .Where(category => category.AllowsBoundParameters)
            .ToList();
        if (modelCategories.Count == 0) return Array.Empty<ElementVolumeCategory>();

        var presentCategoryIds = new HashSet<long>();
        foreach (var element in document.CollectElements()
                     .WherePasses(new ElementMulticategoryFilter(modelCategories.Select(category => category.Id).ToList()))
                     .Instances()
                     .ToElements())
        {
            if (element.Category is not null) presentCategoryIds.Add(element.Category.Id.ToLong());
        }

        return modelCategories
            .Where(category => presentCategoryIds.Contains(category.Id.ToLong()))
            .Select(category => new ElementVolumeCategory(
                category.Id.ToLong(),
                DisplayName(category),
                category.Parent?.Id.ToLong() ?? 0))
            .OrderBy(category => category.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    ///     The categories checked on the first open — «Лестницы» and «Пандусы» together with their
    ///     subcategories («Марши», «Площадки»): Revit computes no built-in volume for any of them.
    ///     Categories the document does not contain or cannot bind a parameter to are left out.
    /// </summary>
    /// <param name="document">The document to read.</param>
    public IReadOnlyList<long> ListDefaultCategoryIds(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var ids = new List<long>();
        var seen = new HashSet<long>();
        var modelCategories = EnumerateModelCategories(document);
        foreach (var builtInCategory in new[] { BuiltInCategory.OST_Stairs, BuiltInCategory.OST_Ramps })
        {
            var categoryId = builtInCategory.ToElementId();
            var category = modelCategories.FirstOrDefault(candidate => candidate.Id.Equals(categoryId));
            if (category is not null) AddBindableIds(category, ids, seen);
        }

        return ids;
    }

    /// <summary>
    ///     Computes the volume of every instance of the selected categories and resolves the current
    ///     parameter state of each element. The method is read-only and runs on the Revit thread.
    /// </summary>
    /// <param name="document">The document to read.</param>
    /// <param name="categoryIds">The element ids of the selected categories.</param>
    /// <param name="settings">The run settings.</param>
    /// <param name="progress">Optional progress sink for the progress window.</param>
    public IReadOnlyList<VolumeRow> Calculate(
        Document document,
        IReadOnlyList<long> categoryIds,
        ElementVolumeSettings settings,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (categoryIds is null) throw new ArgumentNullException(nameof(categoryIds));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var filter = settings.CreateMaterialFilter();
        var parameterName = settings.EffectiveParameterName;
        var elements = CollectElements(document, ResolveCategories(document, categoryIds));
        var rows = new List<VolumeRow>(elements.Count);

        for (var index = 0; index < elements.Count; index++)
        {
            var element = elements[index];
            var volume = CalculateElementVolume(document, element, filter);
            var parameter = FindParameter(element, parameterName);
            var status = EvaluateStatus(parameter, volume, settings.CreateProjectParameter, out var oldValue, out var parameterFound);

            rows.Add(new VolumeRow(
                element.Id.ToLong(),
                element.Category?.Name ?? string.Empty,
                ReadTypeName(document, element),
                volume,
                oldValue,
                parameterFound,
                status));

            var processed = index + 1;
            if (processed % ProgressStep == 0 || processed == elements.Count)
                Report(progress, ElementVolumeText.ElementsProgressFormatText, processed, elements.Count);
        }

        _logger.LogInformation(
            "ElementVolume: рассчитано элементов: {Total}, к записи: {ToWrite}.",
            rows.Count,
            rows.Count(row => row.NeedsWrite));

        return rows;
    }

    /// <summary>
    ///     The elements the calculation runs over: every instance of the selected categories.
    /// </summary>
    private static IReadOnlyList<Element> CollectElements(Document document, IReadOnlyList<Category> categories)
    {
        if (categories.Count == 0) return Array.Empty<Element>();

        return document.CollectElements()
            .WherePasses(new ElementMulticategoryFilter(categories.Select(category => category.Id).ToList()))
            .Instances()
            .ToElements()
            .Where(element => element.Category is not null)
            .ToList();
    }

    /// <summary>
    ///     Resolves the selected category ids against the document, keeping only categories that
    ///     exist, allow bound parameters and belong to the model tree (a subcategory included).
    /// </summary>
    private static IReadOnlyList<Category> ResolveCategories(Document document, IReadOnlyList<long> categoryIds)
    {
        if (categoryIds.Count == 0) return Array.Empty<Category>();

        var wantedIds = new HashSet<long>(categoryIds);
        return EnumerateModelCategories(document)
            .Where(category => category.AllowsBoundParameters && wantedIds.Contains(category.Id.ToLong()))
            .ToList();
    }

    /// <summary>
    ///     The document's model categories together with every their subcategory, depth-first. Revit's
    ///     <c>Settings.Categories</c> holds the top-level categories only, while a part of the model
    ///     lives in a subcategory: stairs runs and landings are «Марши» and «Площадки» under
    ///     «Лестницы», so a set built from the top-level categories drops those elements silently.
    /// </summary>
    private static List<Category> EnumerateModelCategories(Document document)
    {
        var categories = new List<Category>();
        foreach (var category in document.Settings.Categories.EnumerateValues())
        {
            if (category.CategoryType != CategoryType.Model) continue;
            AddWithSubcategories(category, categories);
        }

        return categories;
    }

    private static void AddWithSubcategories(Category category, List<Category> sink)
    {
        sink.Add(category);

        var subcategories = category.SubCategories;
        if (subcategories is null) return;
        foreach (Category subcategory in subcategories) AddWithSubcategories(subcategory, sink);
    }

    /// <summary>
    ///     Adds the ids of the category and its subcategories that can carry the bound parameter: the
    ///     default selection must stay inside what <see cref="ListCategories" /> offers.
    /// </summary>
    private static void AddBindableIds(Category category, List<long> ids, HashSet<long> seen)
    {
        if (category.AllowsBoundParameters && seen.Add(category.Id.ToLong())) ids.Add(category.Id.ToLong());

        var subcategories = category.SubCategories;
        if (subcategories is null) return;
        foreach (Category subcategory in subcategories) AddBindableIds(subcategory, ids, seen);
    }

    /// <summary>
    ///     The display name of a category: the plain name for a top-level category, the parent-qualified
    ///     one («Лестницы: Марши») for a subcategory, so a flat list does not show an unexplained extra
    ///     row that looks like another category.
    /// </summary>
    private static string DisplayName(Category category)
    {
        return category.Parent is { } parent
            ? $"{parent.Name}: {category.Name}"
            : category.Name;
    }

    /// <summary>
    ///     Computes the volume of one element: the sum of its non-finishing material volumes, or the
    ///     geometric volume of its body when Revit reports no material volumes (a ramp). An element
    ///     without geometry and materials yields zero — the row gets the «Нет объёма» status.
    /// </summary>
    private static double CalculateElementVolume(Document document, Element element, MaterialNameFilter filter)
    {
        var materials = new List<(string Name, double VolumeM3)>();
        ICollection<ElementId>? materialIds = null;
        try
        {
            materialIds = element.GetMaterialIds(false);
        }
        catch (Exception)
        {
            // Некоторые виды элементов не сообщают материалы — считать объём по материалам не из чего.
        }

        if (materialIds is not null)
        {
            foreach (var materialId in materialIds)
            {
                try
                {
                    var name = ReadMaterialName(document, materialId);
                    var volumeCubicMeters = element.GetMaterialVolume(materialId).ToUnit(UnitTypeId.CubicMeters);
                    materials.Add((name, volumeCubicMeters));
                }
                catch (Exception)
                {
                    // Объём нечитаемого материала ничего не добавляет; остальные материалы учитываются.
                }
            }
        }

        var reportedVolume = SumVolumes(materials);
        var includedVolume = VolumeRules.SumIncluded(materials, filter);
        var geometricVolume = reportedVolume > VolumeRules.MinimumReportedVolumeCubicMeters
            ? 0.0
            : CalculateGeometricVolume(element);

        return VolumeRules.ChooseVolume(reportedVolume, includedVolume, geometricVolume);
    }

    /// <summary>
    ///     The sum of the material volumes without the finishing exclusion — the check whether Revit
    ///     reports material volumes for the element at all.
    /// </summary>
    private static double SumVolumes(IEnumerable<(string Name, double VolumeM3)> materials)
    {
        var sum = 0.0;
        foreach (var (_, volumeCubicMeters) in materials)
        {
            if (double.IsNaN(volumeCubicMeters) || double.IsInfinity(volumeCubicMeters)) continue;

            sum += volumeCubicMeters;
        }

        return sum;
    }

    /// <summary>
    ///     The volume of the element solids, in cubic meters. Nested geometry instances are followed
    ///     through their transformed instance geometry, which avoids counting the same solid twice.
    /// </summary>
    private static double CalculateGeometricVolume(Element element)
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
            return geometry is null ? 0.0 : SumSolidVolumes(geometry, 0);
        }
        catch (Exception)
        {
            return 0.0;
        }
    }

    /// <summary>Sums the volumes of the solids of one geometry element, following nested instances.</summary>
    private static double SumSolidVolumes(GeometryElement geometry, int depth)
    {
        if (depth > MaxGeometryDepth) return 0.0;

        var sum = 0.0;
        foreach (var geometryObject in geometry)
        {
            switch (geometryObject)
            {
                case Solid solid:
                    sum += ReadSolidVolume(solid);
                    break;

                case GeometryInstance instance:
                    sum += SumSolidVolumes(instance.GetInstanceGeometry(), depth + 1);
                    break;
            }
        }

        return sum;
    }

    /// <summary>
    ///     The volume of one solid in cubic meters; zero for an empty, negative or unreadable solid.
    ///     <see cref="Solid.Volume" /> is signed and throws for invalid geometry.
    /// </summary>
    private static double ReadSolidVolume(Solid solid)
    {
        try
        {
            if (solid.Faces.Size == 0) return 0.0;

            var volume = solid.Volume;
            return volume > 0.0 ? volume.ToUnit(UnitTypeId.CubicMeters) : 0.0;
        }
        catch (Exception)
        {
            return 0.0;
        }
    }

    /// <summary>
    ///     The material name by its id; an empty name when the material is missing or cannot be
    ///     resolved. An empty name is never excluded, so its volume still counts.
    /// </summary>
    private static string ReadMaterialName(Document document, ElementId materialId)
    {
        try
        {
            // Отрицательные id (длинные id Revit 2022/2023, усечённые до int32) не разрешаются.
            if (materialId is null || materialId.ToLong() <= 0) return string.Empty;

            return materialId.ToElement<Material>(document)?.Name ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>
    ///     The element type name; empty when the element has no type or the type cannot be resolved.
    /// </summary>
    private static string ReadTypeName(Document document, Element element)
    {
        try
        {
            var typeId = element.GetTypeId();
            if (typeId is null || typeId == ElementId.InvalidElementId || typeId.ToLong() <= 0) return string.Empty;

            return typeId.ToElement<ElementType>(document)?.Name ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>The parameter by name, or <see langword="null" /> when it is missing or unreadable.</summary>
    private static Parameter? FindParameter(Element element, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(parameterName)) return null;

        try
        {
            return element.FindParameter(parameterName);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     The status of one calculated row: whether the volume is known, whether the parameter can
    ///     take it and whether the current value already matches.
    /// </summary>
    private static VolumeStatus EvaluateStatus(
        Parameter? parameter,
        double volumeCubicMeters,
        bool createMissingParameter,
        out double? oldValueCubicMeters,
        out bool parameterFound)
    {
        oldValueCubicMeters = null;
        parameterFound = parameter is not null;

        if (volumeCubicMeters <= 0.0) return VolumeStatus.NoVolume;
        if (parameter is null) return createMissingParameter ? VolumeStatus.Calculated : VolumeStatus.NoParameter;
        if (!IsVolumeParameter(parameter)) return VolumeStatus.WrongParameterType;
        if (parameter.IsReadOnly) return VolumeStatus.ReadOnly;

        oldValueCubicMeters = ReadParameterVolume(parameter);
        return VolumeRules.NeedsWrite(oldValueCubicMeters, volumeCubicMeters)
            ? VolumeStatus.Calculated
            : VolumeStatus.Unchanged;
    }

    /// <summary>
    ///     Whether the parameter holds a volume: its definition's data type is
    ///     <see cref="SpecTypeId.Volume" />. A project parameter of the Number type named «Объем» is
    ///     not a volume parameter and must not receive a value in cubic feet.
    /// </summary>
    private static bool IsVolumeParameter(Parameter parameter)
    {
        try
        {
            var definition = parameter.Definition;
            return definition is not null && definition.GetDataType().Equals(SpecTypeId.Volume);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The stored parameter value in cubic meters, or <see langword="null" /> when it is empty.</summary>
    private static double? ReadParameterVolume(Parameter parameter)
    {
        try
        {
            if (parameter.StorageType != StorageType.Double || !parameter.HasValue) return null;

            return parameter.AsDouble().ToUnit(UnitTypeId.CubicMeters);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Reports the progress of one step, formatting the localized message for the window.</summary>
    private static void Report(Action<ProgressReport>? progress, string format, int processed, int total)
    {
        if (progress is null) return;

        var message = string.Format(CultureInfo.InvariantCulture, format, processed, total);
        progress(new ProgressReport(message, processed, total));
    }
}
