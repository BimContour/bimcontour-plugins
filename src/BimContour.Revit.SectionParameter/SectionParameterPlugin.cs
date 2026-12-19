using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SectionParameter;

/// <summary>
///     SectionParameter plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly with Revit.
/// </summary>
[UsedImplicitly]
public class SectionParameterPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.SectionParameter";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Sections";

    /// <summary>
    ///     Localized ribbon button label. DisplayName stays single-line: the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Sections";

    private static readonly LocalizedText DisplayText = new("Секции", "Sections");
    private static readonly LocalizedText ButtonText = new("Секции", "Sections");
    private static readonly LocalizedText ToolTipText = new(
        "Заполняет параметр секции на элементах внутри форм",
        "Fills a section parameter on the elements inside forms");
    private static readonly LocalizedText DescriptionText = new(
        "Строит формы, определяет элементы внутри каждой формы и записывает имя формы в выбранный параметр.",
        "Builds forms, finds the elements inside each form and writes the form's name into the selected parameter.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        SectionParameterManager.PersistGeometryIfShown();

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
                Host.TryGetService<ILogger<SectionParameterPlugin>>()
                    ?.LogWarning(exception, "SectionParameter: не удалось закрыть окно прогресса при завершении.");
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
