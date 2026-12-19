using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Cutoff.Core.Settings;
using BimContour.Revit.Cutoff.Views;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;

namespace BimContour.Revit.Cutoff;

/// <summary>
///     «Создание отсечек» plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly
///     with Revit.
/// </summary>
[UsedImplicitly]
public class CutoffPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.Cutoff";

    /// <summary>Localized plugin name, single-line: reused as the plugin window title.</summary>
    public static string DisplayName { get; private set; } = "Fire Cutoffs";

    /// <summary>Localized ribbon button label. DisplayName stays single-line: the window title reuses it.</summary>
    public static string RibbonButtonText { get; private set; } = "Fire Cutoffs";

    private static readonly LocalizedText DisplayText = new("Создание отсечек", "Fire Cutoffs");
    private static readonly LocalizedText ButtonText = new("Создание\nотсечек", "Fire\ncutoffs");
    private static readonly LocalizedText ToolTipText = new(
        "Поднимает помещения до перекрытия, строит 3D-объёмы и пожарные отсечки",
        "Raises rooms to the slab, builds room volumes and fire cutoffs");
    private static readonly LocalizedText DescriptionText = new(
        "Поднимает высоту помещений до фактического низа перекрытия, визуализирует их 3D-формой в рабочем наборе «Demo_RoomVolumes», затем строит внутреннюю и внешнюю отсечки в рабочем наборе «Demo_Cutoffs». Внешняя отсечка строится по фасадным стенам связанной модели.",
        "Raises room height to the actual slab underside, visualizes rooms as 3D shapes in the workset «Demo_RoomVolumes», then builds the internal and external cutoffs in the workset «Demo_Cutoffs». The external cutoff follows facade walls of the linked model.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        CutoffManager.PersistGeometryIfShown();

        // The progress window runs on its own thread and must not outlive the session or a hot
        // replacement of this module.
        try
        {
            Host.TryGetService<ProgressWindowService>()?.Close();
        }
        catch
        {
            // Best-effort cleanup: during Revit shutdown the host may already be partially torn down.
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
