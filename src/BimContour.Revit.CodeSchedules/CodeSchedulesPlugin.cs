using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;

namespace BimContour.Revit.CodeSchedules;

/// <summary>
///     CodeSchedules plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly
///     with Revit.
/// </summary>
[UsedImplicitly]
public class CodeSchedulesPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.CodeSchedules";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Code Schedules";

    /// <summary>
    ///     Localized ribbon button label with an explicit line break. DisplayName stays single-line:
    ///     the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Code\nSchedules";

    private static readonly LocalizedText DisplayText = new("Спецификации по кодам", "Code Schedules");
    private static readonly LocalizedText ButtonText = new("Спецификации\nпо кодам", "Code\nSchedules");
    private static readonly LocalizedText ToolTipText = new(
        "Создание спецификаций по кодам классификатора и по категориям из таблицы заполнения BIM-модели",
        "Create code and category schedules from the BIM model filling table");
    private static readonly LocalizedText DescriptionText = ToolTipText;

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        CodeSchedulesManager.PersistGeometryIfShown();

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

        var panel = BimContourPanel.GetOrCreatePanel(application, BimContourGroups.SemanticModel.Resolve(isRussian));
        if (BimContourPanel.HasPushButton<StartupCommand>(panel)) return;

        var icons = RibbonIcons.For<StartupCommand>();
        panel.AddPushButton<StartupCommand>(RibbonButtonText)
            .SetImage(icons.Small)
            .SetLargeImage(icons.Large)
            .SetToolTip(ToolTipText.Resolve(isRussian))
            .SetLongDescription(DescriptionText.Resolve(isRussian));
    }
}
