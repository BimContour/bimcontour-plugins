using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.WallByFace.Core.Results;
using BimContour.Revit.WallByFace.Services;

namespace BimContour.Revit.WallByFace.Skills;

/// <summary>
///     Builds the target category by the source elements' faces or edges with the plugin's saved
///     settings. Sources come from the tool argument or, when it is omitted, from the current selection.
/// </summary>
public sealed class BuildElementsByFacesSkill : IBimContourSkill, IBimContourSkillWithArguments
{
    private static readonly LocalizedText NameText = new("Элементы по граням", "Elements by faces");
    private static readonly LocalizedText DescriptionText = new(
        "Строит элементы целевой категории по граням или рёбрам исходных элементов с сохранёнными настройками плагина (категория, типоразмер, правила). Аргумент elementIds — исходные элементы; без него берётся текущее выделение в Revit. Изменяет модель.",
        "Builds the target category on the faces or edges of the source elements with the plugin's saved settings (category, type, rules). The elementIds argument lists the source elements; without it the current Revit selection is used. Modifies the model.");

    /// <inheritdoc />
    public string Id => "wallbyface.build";

    /// <inheritdoc />
    public string Plugin => WallByFacePlugin.DisplayName;

    /// <inheritdoc />
    public string Name => NameText.Resolve(BimContourSkillContext.IsRussian);

    /// <inheritdoc />
    public string Description => DescriptionText.Resolve(BimContourSkillContext.IsRussian);

    /// <inheritdoc />
    public bool IsReadOnly => false;

    /// <inheritdoc />
    public IReadOnlyList<BimContourSkillArgument> Arguments => new[]
    {
        new BimContourSkillArgument(
            "elementIds",
            BimContourSkillContext.Text(
                "Id исходных элементов; без аргумента берётся текущее выделение Revit.",
                "Ids of the source elements; without the argument the current Revit selection is used."),
            isArray: true)
    };

    /// <inheritdoc />
    public object Execute(UIApplication application, BimContourSkillArguments arguments)
    {
        var uiDocument = application.ActiveUIDocument
                         ?? throw new InvalidOperationException(BimContourSkillContext.Text(
                             "Откройте документ Revit, чтобы построить элементы по граням.",
                             "Open a Revit document to build elements by faces."));

        var document = uiDocument.Document;
        var sources = ResolveSources(document, uiDocument, arguments);
        if (sources.Count == 0)
            throw new InvalidOperationException(BimContourSkillContext.Text(
                "Не выбраны исходные элементы: передайте elementIds или выделите элементы в Revit.",
                "No source elements: pass elementIds or select the elements in Revit."));

        var settings = Host.GetService<JsonSettingsStore<AppSettings>>().Load();
        var rows = Host.GetService<ElementBuildService>()
            .Build(document, sources, settings, application.MainWindowHandle);

        return new
        {
            sources = rows.Count,
            built = rows.Count(row => row.Status == BuildStatus.Built),
            skipped = rows.Count(row => row.Status == BuildStatus.Skipped),
            failed = rows.Count(row => row.Status == BuildStatus.Error),
            created = rows.Sum(row => row.CreatedCount),
            areaSquareMeters = Math.Round(rows.Sum(row => row.AreaSquareMeters), 3),
            rows = rows.Select(row => new
            {
                id = row.ElementId,
                category = row.CategoryName,
                status = row.Status.ToString(),
                created = row.CreatedCount,
                message = row.Message
            })
        };
    }

    private static List<Element> ResolveSources(
        Document document,
        UIDocument uiDocument,
        BimContourSkillArguments arguments)
    {
        var elementIds = arguments.GetInt64List("elementIds");
        if (elementIds.Count == 0)
            elementIds = uiDocument.Selection.GetElementIds()
                .Select(ElementIdCompat.ToLong)
                .Where(id => id > 0)
                .ToList();

        var elements = new List<Element>(elementIds.Count);
        foreach (var id in elementIds)
        {
            if (!ElementIdCompat.TryCreate(id, out var elementId)) continue;

            var element = document.GetElement(elementId);
            if (element is not null) elements.Add(element);
        }

        return elements;
    }
}
