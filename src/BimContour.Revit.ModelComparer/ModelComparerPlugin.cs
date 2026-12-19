using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;

namespace BimContour.Revit.ModelComparer;

/// <summary>
///     «Сравнение моделей» plugin module: loaded by the BimContour.Revit.Host add-in, not registered
///     directly with Revit.
/// </summary>
[UsedImplicitly]
public class ModelComparerPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.ModelComparer";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Model Comparison";

    /// <summary>
    ///     Localized ribbon button label. DisplayName stays single-line: the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Compare models";

    private static readonly LocalizedText DisplayText = new("Сравнение моделей", "Model Comparison");
    private static readonly LocalizedText ButtonText = new("Сравнение\nмоделей", "Compare\nmodels");
    private static readonly LocalizedText ToolTipText = new(
        "Сравнивает две открытые версии модели: элементы, которых нет в одной из них, и расхождения кода классификатора",
        "Compares two open model versions: elements missing from one of them and classification-code differences");
    private static readonly LocalizedText DescriptionText = new(
        "Сравнивает две открытые версии одной модели: какие элементы удалены или добавлены и у каких сопоставленных элементов различается «Код по классификатору». Дашборд показывает счётчики и разбивку по категориям, элементы выделяются в старой или новой модели. В модель ничего не записывается.",
        "Compares two open versions of one model: elements removed or added and matched elements whose classification code differs. The dashboard shows the counters and the category breakdown; elements are selected in the old or the new model. Nothing is written to the model.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        ModelComparerManager.PersistGeometryIfShown();

        // The progress window runs on its own thread and must not outlive the session or a hot
        // replacement of this module.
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
