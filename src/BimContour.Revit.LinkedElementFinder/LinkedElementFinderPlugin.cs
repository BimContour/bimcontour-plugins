using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LinkedElementFinder;

/// <summary>
///     «Поиск в связях» plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly
///     with Revit.
/// </summary>
[UsedImplicitly]
public class LinkedElementFinderPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.LinkedElementFinder";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Link Finder";

    /// <summary>
    ///     Localized ribbon button label. DisplayName stays single-line: the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Link Finder";

    private static readonly LocalizedText DisplayText = new("Поиск в связях", "Link Finder");
    private static readonly LocalizedText ButtonText = new("Поиск в связях\nпо Id", "Find element\nby ID");
    private static readonly LocalizedText ToolTipText = new(
        "Ищет элементы по Id в связанных моделях и открывает 3D-вид на найденном элементе",
        "Finds elements by id in linked models and opens a 3D view on the found element");
    private static readonly LocalizedText DescriptionText = new(
        "Выберите связанные модели и вставьте Id элементов: плагин найдёт их, покажет в 3D-виде с секционным боксом вокруг элемента и вернёт Id элемента, указанного в связи.",
        "Pick linked models and paste element ids: the plugin finds them, shows them in a 3D view with a section box around the element, and reports the id of an element picked in a link.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        LinkedElementFinderManager.PersistGeometryIfShown();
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
