using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.ElementArea.Localization;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementArea;

/// <summary>
///     ElementArea plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly
///     with Revit.
/// </summary>
[UsedImplicitly]
public class ElementAreaPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.ElementArea";

    /// <summary>Localized plugin name, single-line: reused as the plugin window title.</summary>
    public static string DisplayName { get; private set; } = "Element Area";

    /// <summary>
    ///     Localized ribbon button label with an explicit line break. DisplayName stays single-line:
    ///     the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Element\nArea";

    private static readonly LocalizedText DisplayText = new("Площадь элементов", "Element Area");
    private static readonly LocalizedText ButtonText = new("Площадь\nэлементов", "Element\nArea");
    private static readonly LocalizedText ToolTipText = new(
        "Считает площадь облицовки (лицевой плоскости) панелей по граням и записывает её в параметр",
        "Computes the cladding area (front plane) of the face panels and writes it into a parameter");
    private static readonly LocalizedText DescriptionText = new(
        "Собирает DirectShape категории «Стены» с комментарием «Облицовка по грани» и считает площадь облицовки — лицевую (широкую) плоскость панели: наибольшую плоскую грань каждого тела, а не полную площадь поверхности. Показывает сводку и таблицу «ИД | Уровень | Площадь, м² | Статус» с фильтрами; «Записать площадь» пишет значения в параметр экземпляра одной транзакцией, при отсутствии параметра создаёт проектный параметр типа «Площадь» и привязывает его к категориям посчитанных элементов (ФОП документа не изменяется). Переключатель «Только выделенные в модели» считает только текущее выделение — любые элементы.",
        "Collects the DirectShape elements of the «Walls» category whose comment is «Облицовка по грани» and computes the cladding area — the front (wide) plane of the panel, the largest planar face of each solid, not the full surface. Shows the summary and the «Id | Level | Area, m² | Status» table with column filters; «Write area» writes the values into the instance parameter in one transaction and, when the parameter is missing, creates a project parameter of the Area type bound to the categories of the counted elements (the document's shared parameter file is not modified). The «Selected in the model only» switch counts the current selection — any elements.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        ElementAreaManager.PersistGeometryIfShown();

        // The progress window runs on its own thread and must not outlive the session.
        try
        {
            Host.TryGetService<ProgressWindowService>()?.Close();
        }
        catch (Exception exception)
        {
            // Shutdown must not fail because the window could not be closed.
            try
            {
                Host.TryGetService<ILogger<ElementAreaPlugin>>()
                    ?.LogWarning(exception, "ElementArea: не удалось закрыть окно прогресса при завершении.");
            }
            catch
            {
                // Diagnostics must not break shutdown either.
            }
        }
    }

    private static void CreateRibbon(UIControlledApplication application)
    {
        var isRussian = application.IsRussian();
        ElementAreaText.UseLanguage(isRussian);
        DisplayName = DisplayText.Resolve(isRussian);
        RibbonButtonText = ButtonText.Resolve(isRussian);

        var panel = BimContourPanel.GetOrCreatePanel(application, BimContourGroups.Model.Resolve(isRussian));
        if (BimContourPanel.HasPushButton<StartupCommand>(panel)) return;

        var icons = RibbonIcons.For<StartupCommand>();
        panel.AddPushButton<StartupCommand>(RibbonButtonText)
            .SetImage(icons.Small)
            .SetLargeImage(icons.Large)
            .SetToolTip(ToolTipText.Resolve(isRussian))
            .SetLongDescription(DescriptionText.Resolve(isRussian));
    }
}
