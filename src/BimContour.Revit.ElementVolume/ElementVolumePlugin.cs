using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.ElementVolume.Localization;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementVolume;

/// <summary>
///     ElementVolume plugin module: loaded by the BimContour.Revit.Host add-in, not registered
///     directly with Revit.
/// </summary>
[UsedImplicitly]
public class ElementVolumePlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.ElementVolume";

    /// <summary>Localized plugin name, single-line: reused as the plugin window title.</summary>
    public static string DisplayName { get; private set; } = "Element Volume";

    /// <summary>
    ///     Localized ribbon button label with an explicit line break. DisplayName stays single-line:
    ///     the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Element\nVolume";

    private static readonly LocalizedText DisplayText = new("Объём элементов", "Element Volume");
    private static readonly LocalizedText ButtonText = new("Объём\nэлементов", "Element\nVolume");
    private static readonly LocalizedText ToolTipText = new(
        "Считает объём элементов по объёмам материалов без отделки и записывает его в параметр",
        "Computes the element volume from its material volumes without finishing and writes it into a parameter");
    private static readonly LocalizedText DescriptionText = new(
        "Заполняет параметр «Объем» (экземпляр, тип «Объём») у элементов выбранных категорий — по умолчанию у системных лестниц и пандусов, где встроенного объёма нет. Объём — сумма объёмов материалов элемента без отделочных материалов; у пандуса Revit объёмов материалов не считает, поэтому объём берётся по геометрии. При необходимости параметр создаётся как параметр проекта и привязывается к категориям.",
        "Fills the «Объем» parameter (instance, Volume type) of the selected categories — the built-in stairs and ramps by default, which have no built-in volume. The volume is the sum of the element's material volumes without finishing materials; Revit reports no material volumes for ramps, so their volume comes from the geometry. The parameter is created as a project parameter and bound to the categories when missing.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        ElementVolumeManager.PersistGeometryIfShown();

        // Окно прогресса живёт в своём потоке и не должно пережить сессию.
        try
        {
            Host.TryGetService<ProgressWindowService>()?.Close();
        }
        catch (Exception exception)
        {
            // Завершение не должно падать из-за того, что окно не закрылось.
            try
            {
                Host.TryGetService<ILogger<ElementVolumePlugin>>()
                    ?.LogWarning(exception, "ElementVolume: не удалось закрыть окно прогресса при завершении.");
            }
            catch
            {
                // И диагностика не должна ломать завершение.
            }
        }
    }

    private static void CreateRibbon(UIControlledApplication application)
    {
        var isRussian = application.IsRussian();
        ElementVolumeText.UseLanguage(isRussian);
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
