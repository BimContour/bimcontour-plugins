using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.RailingFlip.Localization;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Ribbon;

namespace BimContour.Revit.RailingFlip;

/// <summary>
///     RailingFlip plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly
///     with Revit.
/// </summary>
[UsedImplicitly]
public class RailingFlipPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.RailingFlip";

    /// <summary>Localized plugin name, single-line: reused as the plugin window title.</summary>
    public static string DisplayName { get; private set; } = "Railing Flip";

    /// <summary>
    ///     Localized ribbon button label with an explicit line break. DisplayName stays single-line:
    ///     the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Flip\nrailings";

    private static readonly LocalizedText DisplayText = new("Переворот ограждений", "Railing Flip");
    private static readonly LocalizedText ButtonText = new("Переворот\nограждений", "Flip\nrailings");
    private static readonly LocalizedText ToolTipText = new(
        "Разворачивает траекторию (линию эскиза) выбранных ограждений на 180°",
        "Turns the trajectory (sketch line) of the selected railings by 180°");
    private static readonly LocalizedText DescriptionText = new(
        "Разворачивает траекторию (линию эскиза) выбранных ограждений на 180°: линия эскиза траектории заменяется обратной (Railing.GetPath → обратные кривые → Railing.SetPath), поэтому верхний поручень/профиль-отлив разворачивается в другую сторону, а геометрия трассы остаётся на месте. Это не Railing.Flip. Выделите ограждения на виде, откройте плагин, проверьте список и нажмите «Перевернуть траекторию на 180°». Одна транзакция — Ctrl+Z отменяет весь прогон; рабочие наборы выкупаются автоматически.",
        "Turns the trajectory (sketch line) of the selected railings by 180°: the trajectory sketch line is replaced with the reversed one (Railing.GetPath → reversed curves → Railing.SetPath), so the top rail / flashing profile turns to the other side while the path geometry stays in place. This is not Railing.Flip. Select railings in the view, open the plugin, check the list and press «Flip trajectory 180°». One transaction — Ctrl+Z undoes the whole run; worksets are checked out automatically.");

    /// <summary>Resolves the module's texts and ribbon labels for the session language.</summary>
    /// <param name="isRussian">Whether the Revit UI language is Russian.</param>
    public static void ApplyLanguage(bool isRussian)
    {
        RailingFlipText.UseLanguage(isRussian);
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
        RailingFlipManager.PersistGeometryIfShown();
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
