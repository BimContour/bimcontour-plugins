using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelInitializator;

/// <summary>
///     ModelInitializator plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly with Revit.
/// </summary>
[UsedImplicitly]
public class ModelInitializatorPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.ModelInitializator";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Template Library";

    /// <summary>
    ///     Localized ribbon button label with an explicit line break. DisplayName stays single-line:
    ///     the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Template\nLibrary";

    private static readonly LocalizedText DisplayText = new("Библиотека шаблонов", "Template Library");
    private static readonly LocalizedText ButtonText = new("Библиотека\nшаблонов", "Template\nLibrary");
    private static readonly LocalizedText ToolTipText = new("Библиотека шаблонов", "Template library");
    private static readonly LocalizedText DescriptionText = new(
        "Добавляет в модель общие параметры, виды и спецификации из библиотеки шаблонов.",
        "Adds shared parameters, views and schedules from the template library to the model.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        ModelInitializatorManager.PersistGeometryIfShown();

        try
        {
            Host.TryGetService<ProgressWindowService>()?.Close();
        }
        catch (Exception exception)
        {
            LogShutdownWarning(exception);
        }
    }

    private static void LogShutdownWarning(Exception exception)
    {
        try
        {
            Host.TryGetService<ILogger<ModelInitializatorPlugin>>()
                ?.LogWarning(exception, "Could not close the progress window during shutdown.");
        }
        catch
        {
            // Shutdown must not fail because diagnostics could not be resolved.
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
