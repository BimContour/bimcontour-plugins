using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.RoomPurpose;

/// <summary>
///     RoomPurpose plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly with Revit.
/// </summary>
[UsedImplicitly]
public class RoomPurposePlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.RoomPurpose";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Room type";

    /// <summary>
    ///     Localized ribbon button label with an explicit line break. DisplayName stays single-line:
    ///     the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Room\ntype";

    private static readonly LocalizedText DisplayText = new("Тип помещения", "Room type");
    private static readonly LocalizedText ButtonText = new("Тип\nпомещения", "Room\ntype");
    private static readonly LocalizedText ToolTipText = new(
        "Заполняет параметр типа помещения дверей и люков по правилам",
        "Fills the room-type parameter of doors and hatches by rules");
    private static readonly LocalizedText DescriptionText = new(
        "Определяет тип помещения двери или люка по хост-стене, смежным помещениям и имени семейства/типоразмера и записывает его в выбранный параметр.",
        "Derives the room type of a door or hatch from the host wall, the adjacent rooms and the family/type name and writes it into the selected parameter.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        RoomPurposeManager.PersistGeometryIfShown();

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
                Host.TryGetService<ILogger<RoomPurposePlugin>>()
                    ?.LogWarning(exception, "RoomPurpose: не удалось закрыть окно прогресса при завершении.");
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
        DisplayName = DisplayText.Resolve(isRussian);
        RibbonButtonText = ButtonText.Resolve(isRussian);

        var panel = BimContourPanel.GetOrCreatePanel(application, BimContourGroups.Parameters.Resolve(isRussian));
        if (BimContourPanel.HasPushButton<StartupCommand>(panel)) return;

        var icons = RibbonIcons.For<StartupCommand>();
        panel.AddPushButton<StartupCommand>(RibbonButtonText)
            .SetImage(icons.Small)
            .SetLargeImage(icons.Large)
            .SetToolTip(ToolTipText.Resolve(isRussian))
            .SetLongDescription(DescriptionText.Resolve(isRussian));
    }
}
