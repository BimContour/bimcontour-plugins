using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter;

/// <summary>
///     LevelParameter plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly with Revit.
/// </summary>
[UsedImplicitly]
public class LevelParameterPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.LevelParameter";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Fill Level Parameter";

    /// <summary>
    ///     Localized ribbon button label with an explicit line break. DisplayName stays single-line:
    ///     the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Fill Level\nParameter";

    private static readonly LocalizedText DisplayText = new("Заполнение параметра этажа", "Fill Level Parameter");
    private static readonly LocalizedText ButtonText = new("Заполнение\nпараметра этажа", "Fill Level\nParameter");
    private static readonly LocalizedText ToolTipText = new("Заполняет параметр этажа на элементах по уровням", "Fills a level parameter on elements, level by level");
    private static readonly LocalizedText DescriptionText = new(
        "Записывает заданное значение в выбранный параметр на всех элементах каждого отмеченного уровня.",
        "Writes the configured value into the selected parameter on every element of each checked level.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        LevelParameterManager.PersistGeometryIfShown();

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
                Host.TryGetService<ILogger<LevelParameterPlugin>>()
                    ?.LogWarning(exception, "LevelParameter: не удалось закрыть окно прогресса при завершении.");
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
