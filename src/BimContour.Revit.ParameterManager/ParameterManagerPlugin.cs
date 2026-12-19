using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;

namespace BimContour.Revit.ParameterManager;

/// <summary>
///     ParameterManager plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly with Revit.
/// </summary>
[UsedImplicitly]
public class ParameterManagerPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.ParameterManager";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Parameter Manager";

    /// <summary>
    ///     Localized ribbon button label with an explicit line break. DisplayName stays single-line:
    ///     the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Parameter\nManager";

    private static readonly LocalizedText DisplayText = new("Менеджер параметров", "Parameter Manager");
    private static readonly LocalizedText ButtonText = new("Менеджер\nпараметров", "Parameter\nManager");
    private static readonly LocalizedText ToolTipText = new("Перенос значений параметров", "Transfer parameter values");
    private static readonly LocalizedText DescriptionText = new(
        "Переносит значения из одного параметра в другой или из основного элемента во вложенные.",
        "Transfers values from one parameter to another, or from a host element to its nested elements.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        ParameterTransferManager.PersistGeometryIfShown();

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
