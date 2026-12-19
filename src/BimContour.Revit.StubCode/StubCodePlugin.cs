using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.StubCode;

/// <summary>
///     «Элементы без геометрии» plugin module: loaded by the BimContour.Revit.Host add-in, not
///     registered directly with Revit.
/// </summary>
[UsedImplicitly]
public class StubCodePlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.StubCode";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Elements without geometry";

    /// <summary>
    ///     Localized ribbon button label with an explicit line break. DisplayName stays single-line:
    ///     the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Elements\nwithout geometry";

    private static readonly LocalizedText DisplayText = new("Элементы без геометрии", "Elements without geometry");
    private static readonly LocalizedText ButtonText = new("Элементы\nбез геометрии", "Elements\nwithout geometry");
    private static readonly LocalizedText ToolTipText = new(
        "Пишет код-заглушку (по умолчанию 999) в параметр типа элементов, которые не отображаются в 3D виде",
        "Writes the stub code (999 by default) into the type parameter of elements that cannot be shown in a 3D view");
    private static readonly LocalizedText DescriptionText = new(
        "Находит элементы, которые нельзя показать в 3D виде (только для 2D вида или без габаритов в модели), и записывает им код-заглушку в текстовый параметр типа. Такие элементы не классифицируются, а код-заглушка «999» означает «не классифицировано».",
        "Finds elements that cannot be shown in a 3D view (2D-view-only or without model extents) and writes the stub code into their text type parameter. Such elements cannot be classified, and the stub code «999» means «not classified».");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        StubCodeManager.PersistGeometryIfShown();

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
                Host.TryGetService<ILogger<StubCodePlugin>>()
                    ?.LogWarning(exception, "StubCode: не удалось закрыть окно прогресса при завершении.");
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
