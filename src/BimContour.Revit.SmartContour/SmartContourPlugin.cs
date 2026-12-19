using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SmartContour;

/// <summary>
///     «Умные контуры» plugin module: loaded by the BimContour.Revit.Host add-in, not registered
///     directly with Revit.
/// </summary>
[UsedImplicitly]
public class SmartContourPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.SmartContour";

    /// <summary>Localized plugin name, single-line: reused as the plugin window title.</summary>
    public static string DisplayName { get; private set; } = "Smart Contours";

    /// <summary>Localized ribbon button label with an explicit line break.</summary>
    public static string RibbonButtonText { get; private set; } = "Smart\ncontours";

    private static readonly LocalizedText DisplayText = new("Умные контуры", "Smart Contours");
    private static readonly LocalizedText ButtonText = new("Умные\nконтуры", "Smart\ncontours");
    private static readonly LocalizedText ToolTipText = new(
        "Строит плотный контур обрезки вида по содержимому и общий контур объединения перекрытий",
        "Builds a tight crop contour around the view content and a union contour of floors");
    private static readonly LocalizedText DescriptionText = new(
        "Два инструмента: обрезка вида по содержимому (плотный прямоугольный контур вокруг видимых элементов и помещений) и общий контур перекрытий (объединение контуров плит с поиском внутренних рёбер, проёмов и линий периметра). Контуры строятся теми же алгоритмами, что и в опалубке: слияние близких граней, сетка покрытия, сшивка сторон и объединение коллинеарных линий.",
        "Two tools: crop the view to its content (a tight rectilinear contour around visible elements and rooms) and build the union contour of floors (merged slab outlines with inner edges, openings and perimeter lines). The contours use the formwork algorithms: face snapping, coverage grid, side stitching and collinear merging.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        SmartContourManager.PersistGeometryIfShown();

        try
        {
            Host.TryGetService<ProgressWindowService>()?.Close();
        }
        catch (Exception exception)
        {
            try
            {
                Host.TryGetService<ILogger<SmartContourPlugin>>()
                    ?.LogWarning(exception, "SmartContour: не удалось закрыть окно прогресса при завершении.");
            }
            catch
            {
                // Diagnostics must not break shutdown.
            }
        }
    }

    private static void CreateRibbon(UIControlledApplication application)
    {
        var isRussian = application.IsRussian();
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
