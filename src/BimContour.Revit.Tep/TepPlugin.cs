using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Tep;

/// <summary>
///     «ТЭП» plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly with Revit.
/// </summary>
[UsedImplicitly]
public class TepPlugin : IBimContourPlugin
{
    private static readonly LocalizedText DisplayText = new("ТЭП", "TEP");
    private static readonly LocalizedText ButtonText = new("ТЭП\nпоказатели", "TEP\nindicators");
    private static readonly LocalizedText ToolTipText = new(
        "Считает технико-экономические показатели модели и показывает проверочный след каждой позиции",
        "Calculates the technical and economic indicators of the model and shows the calculation trace of every position");
    private static readonly LocalizedText DescriptionText = new(
        "Считает технико-экономические показатели (ТЭП) по активному документу и загруженным связям: количество этажей, высоты этажей и типового этажа, площади, периметры, объёмы, машиноместа. Площади и объёмы считаются по плитам перекрытия КР, периметры — по построенным плагином стенам; после расчёта плагин сверяет данные с моделью. У каждой позиции виден проверочный след — какие этажи, документы и формулы дали значение. В модель ничего не записывается.",
        "Calculates the technical and economic indicators (TEP) of the active document and its loaded links per corpus: floor counts, floor and typical floor heights, areas, perimeters, volumes, parking spaces. The corpus is selected on the «Расчёт» tab; every position shows its calculation trace: which floors, documents and formulas produced the value. Nothing is written to the model.");

    private static ILogger<TepPlugin>? _logger;

    public string Name => "BimContour.Revit.Tep";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "ТЭП";

    /// <summary>
    ///     Localized ribbon button label with an explicit line break. <see cref="DisplayName" /> stays
    ///     single-line: the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "ТЭП\nпоказатели";

    public void OnStartup(UIControlledApplication application)
    {
        ResolveNames(application.IsRussian());
        Host.Start(application.ControlledApplication);
        _logger = Host.GetService<ILogger<TepPlugin>>();
        _logger.LogInformation("Tep plugin started.");
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        _logger?.LogInformation("Tep plugin stopped.");

        TepManager.PersistGeometryIfShown();

        // The progress window runs on its own thread and must not outlive the session. Resolving the
        // manager would construct the WPF window on a session that never opened it, so the shutdown
        // only touches it when a command actually created it.
        if (!TepManager.IsCreated) return;

        try
        {
            // An in-flight run must not keep waiting for the Revit thread during shutdown.
            var manager = Host.TryGetService<TepManager>();
            manager?.CancelCalculations();
            manager?.CloseProgress();
        }
        catch (Exception exception)
        {
            _logger?.LogWarning(exception, "Tep: не удалось закрыть окно прогресса при завершении.");
        }
    }

    /// <summary>
    ///     Resolves localized names (window title, ribbon text) for the given Revit language. Called
    ///     by <see cref="OnStartup" /> both at Revit startup and for a hot-loaded build.
    /// </summary>
    internal static void ResolveNames(bool isRussian)
    {
        DisplayName = DisplayText.Resolve(isRussian);
        RibbonButtonText = ButtonText.Resolve(isRussian);
    }

    private static void CreateRibbon(UIControlledApplication application)
    {
        var isRussian = application.IsRussian();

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
