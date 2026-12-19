using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SmartMarks;

/// <summary>
///     «Умные марки» plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly
///     with Revit.
/// </summary>
[UsedImplicitly]
public class SmartMarksPlugin : IBimContourPlugin
{
    /// <inheritdoc />
    public string Name => "BimContour.Revit.SmartMarks";

    /// <summary>Localized plugin name, single-line: reused as the plugin window title.</summary>
    public static string DisplayName { get; private set; } = "Smart Marks";

    /// <summary>Localized ribbon button label with an explicit line break.</summary>
    public static string RibbonButtonText { get; private set; } = "Smart\nmarks";

    private static readonly LocalizedText DisplayText = new("Умные марки", "Smart Marks");
    private static readonly LocalizedText ButtonText = new("Умные\nмарки", "Smart\nmarks");
    private static readonly LocalizedText ToolTipText = new(
        "Расставляет марки помещений без пересечений с видимыми элементами и с другими марками",
        "Places room tags without overlapping visible elements or other tags");
    private static readonly LocalizedText DescriptionText = new(
        "Умная расстановка марок помещений: контур помещения и видимые элементы превращаются в " +
        "препятствия, кандидаты сетки внутри помещения отбрасываются при пересечении, а лучшая точка " +
        "выбирается по зазору до стен и близости к центру. Если места нет — марка уходит в соседнее " +
        "помещение или за границу вида с прямой выноской. Результат — таблица с зазором, выноской и " +
        "остаточными пересечениями.",
        "Smart room-tag placement: the room outline and visible elements become obstacles, grid " +
        "candidates that overlap them are rejected, and the best spot wins by wall clearance and " +
        "distance to the room anchor. When there is no space, the tag moves to a neighbour room or " +
        "outside the view with a straight leader. The results table shows clearance, leader and any " +
        "remaining overlaps.");

    /// <inheritdoc />
    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    /// <inheritdoc />
    public void OnShutdown(UIControlledApplication application)
    {
        SmartMarksManager.PersistGeometryIfShown();

        try
        {
            Host.TryGetService<ProgressWindowService>()?.Close();
        }
        catch (Exception exception)
        {
            try
            {
                Host.TryGetService<ILogger<SmartMarksPlugin>>()
                    ?.LogWarning(exception, "SmartMarks: не удалось закрыть окно прогресса при завершении.");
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
