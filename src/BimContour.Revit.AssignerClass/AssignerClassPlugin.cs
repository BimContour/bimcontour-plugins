using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.AssignerClass.ViewModels;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;

namespace BimContour.Revit.AssignerClass;

/// <summary>
///     AssignerClass plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly with Revit.
/// </summary>
[UsedImplicitly]
public class AssignerClassPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.AssignerClass";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Class Assigner";

    /// <summary>
    ///     Localized ribbon button label with an explicit line break. DisplayName stays single-line:
    ///     the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Class\nAssigner";

    private static readonly LocalizedText DisplayText = new("Назначатель класса", "Class Assigner");
    private static readonly LocalizedText ButtonText = new("Назначатель\nкласса", "Class\nAssigner");
    private static readonly LocalizedText ToolTipText = new("Назначатель класса", "Class assigner");
    private static readonly LocalizedText DescriptionText = new(
        "Назначает элементам модели код по классификатору с помощью ИИ.",
        "Assigns a classifier code to model elements using AI.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        // A run must not outlive the session; the window geometry is persisted afterwards.
        try
        {
            Host.TryGetService<AssignmentPipelineService>()?.Cancel();
        }
        catch (Exception)
        {
            // Shutdown must not fail because the pipeline could not be resolved.
        }

        // A progress window lives on its own thread and must not outlive the session.
        try
        {
            Host.TryGetService<ProgressWindowService>()?.Close();
        }
        catch (Exception)
        {
            // Shutdown must not fail because the progress window could not be closed.
        }

        // The live «Позиции» view model is owned by the singleton MainViewModel (the tab view
        // models themselves are transient), so it is resolved through it.
        try
        {
            Host.TryGetService<MainViewModel>()?.Positions.CancelFill();
        }
        catch (Exception)
        {
            // Shutdown must not fail because the fill could not be cancelled.
        }

        AssignerClassManager.PersistGeometryIfShown();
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
