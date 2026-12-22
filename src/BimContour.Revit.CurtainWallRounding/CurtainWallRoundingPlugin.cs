using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.CurtainWallRounding.Localization;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Ribbon;

namespace BimContour.Revit.CurtainWallRounding;

/// <summary>
///     Curtain wall rounding plugin module: loaded by the BimContour.Revit.Host add-in, not
///     registered directly with Revit.
/// </summary>
[UsedImplicitly]
public class CurtainWallRoundingPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.CurtainWallRounding";

    /// <summary>Localized plugin name, single-line: reused as the plugin window title.</summary>
    public static string DisplayName { get; private set; } = "Curtain Wall Rounding";

    /// <summary>Localized ribbon button label with an explicit line break.</summary>
    public static string RibbonButtonText { get; private set; } = "Round\ncurtain wall";

    private static readonly LocalizedText DisplayText = new("Округление длины витража", "Curtain Wall Rounding");
    private static readonly LocalizedText ButtonText = new("Округление\nвитража", "Round\ncurtain wall");
    private static readonly LocalizedText ToolTipText = new(
        "Округляет длину витражей до значения, кратного 5 мм",
        "Rounds curtain wall lengths to a multiple of 5 mm");
    private static readonly LocalizedText DescriptionText = new(
        "Округляет длину стены-витража (длину линии расположения) до значения, кратного 5 мм: до ближайшего, вверх или вниз. Сначала «Рассчитать» показывает таблицу «Длина до / Длина после», затем «Округлить» сдвигает конец линии и сохраняет результат одной операцией (Ctrl+Z отменяет весь прогон). Можно обработать все витражи или только выделенные; если конец витража закреплён ограничением, автоматическая привязка пробует свободный конец, а неподдавшиеся витражи возвращаются к исходной длине и попадают в ошибки.",
        "Rounds the curtain wall length (the location line length) to a multiple of 5 mm: nearest, up or down. First «Calculate» shows the «Length before / Length after» table, then «Round» moves the line end and commits the result in one operation (Ctrl+Z undoes the whole run). All curtain walls or only the selected ones can be processed; when a wall end is held by a constraint, the automatic anchor tries the free end, and walls that still cannot be rounded are reverted and reported as errors.");

    /// <summary>Resolves the module's texts and ribbon labels for the session language.</summary>
    /// <param name="isRussian">Whether the Revit UI language is Russian.</param>
    public static void ApplyLanguage(bool isRussian)
    {
        CurtainWallRoundingText.UseLanguage(isRussian);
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
        var manager = Host.TryGetService<Lazy<CurtainWallRoundingManager>>();
        if (manager is { IsValueCreated: true }) manager.Value.PersistGeometryIfShown();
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
