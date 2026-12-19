using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementLength;

/// <summary>
///     ElementLength plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly
///     with Revit.
/// </summary>
[UsedImplicitly]
public class ElementLengthPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.ElementLength";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Element Sections";

    /// <summary>
    ///     Localized ribbon button label with an explicit line break. DisplayName stays single-line:
    ///     the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Element\nSections";

    private static readonly LocalizedText DisplayText = new("Сечения элементов", "Element Sections");
    private static readonly LocalizedText ButtonText = new("Сечения\nэлементов", "Element\nSections");
    private static readonly LocalizedText ToolTipText = new(
        "Группирует элементы по геометрии сечения и назначает массу погонного метра",
        "Groups elements by section geometry and assigns the mass per running meter");
    private static readonly LocalizedText DescriptionText = new(
        "Строит группы элементов с одинаковым сечением (по геометрии) и записывает массу погонного метра в параметр типа.",
        "Builds groups of elements with the same section geometry and writes the mass per running meter into a type parameter.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        ElementLengthManager.PersistGeometryIfShown();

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
                Host.TryGetService<ILogger<ElementLengthPlugin>>()
                    ?.LogWarning(exception, "ElementLength: не удалось закрыть окно прогресса при завершении.");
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
