using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.PanelToWall.Localization;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;

namespace BimContour.Revit.PanelToWall;

/// <summary>
///     PanelToWall plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly
///     with Revit.
/// </summary>
[UsedImplicitly]
public class PanelToWallPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.PanelToWall";

    /// <summary>Localized plugin name, single-line: reused as the plugin window title.</summary>
    public static string DisplayName { get; private set; } = "Curtain panel to wall";

    /// <summary>
    ///     Localized ribbon button label with an explicit line break. DisplayName stays single-line:
    ///     the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Panel\nto wall";

    private static readonly LocalizedText DisplayText = new("Панель витража → стена", "Curtain panel to wall");
    private static readonly LocalizedText ButtonText = new("Панель\nвитража → стена", "Panel\nto wall");
    private static readonly LocalizedText ToolTipText = new(
        "Убирает нижний ряд панелей витража и заменяет его стенами того же габарита",
        "Removes the bottom row of a curtain wall and replaces it with walls of the same size");
    private static readonly LocalizedText DescriptionText = new(
        "Убирает нижний ряд панелей витража (по умолчанию — «Demo_Insulation_240»): витраж уменьшается снизу на высоту панелей, а на их месте создаются стены того же габарита. Верхние ряды, окна и стены-панели витража сохраняются. Выделите панель нижнего ряда или сам витраж, откройте плагин, проверьте таблицу и нажмите «Заменить нижний ряд стенами». Весь запуск — одна транзакция; ошибка на витраже откатывает только его шаги, витраж пропускается; рабочие наборы выкупаются автоматически.",
        "Removes the bottom row of a curtain wall (by default «Demo_Insulation_240»): the wall shrinks from the bottom by the panel height and walls of the same size take the panels' place. Upper rows, windows and wall-panels of the curtain wall are preserved. Select a bottom-row panel or the curtain wall itself, open the plugin, check the table and press «Replace bottom row with walls». The whole run is one transaction; an error rolls back only that curtain wall's steps and skips it; worksets are checked out automatically.");

    /// <summary>Resolves the module's texts and ribbon labels for the session language.</summary>
    /// <param name="isRussian">Whether the Revit UI language is Russian.</param>
    public static void ApplyLanguage(bool isRussian)
    {
        PanelToWallText.UseLanguage(isRussian);
        PanelToWallSettingsText.UseLanguage(isRussian);
        DisplayName = DisplayText.Resolve(isRussian);
        RibbonButtonText = ButtonText.Resolve(isRussian);
    }

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        Host.TryGetService<ProgressWindowService>()?.Close();
        PanelToWallManager.PersistGeometryIfShown();
    }

    private static void CreateRibbon(UIControlledApplication application)
    {
        var isRussian = application.IsRussian();
        ApplyLanguage(isRussian);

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
