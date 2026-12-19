using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.MullionMerge;

[UsedImplicitly]
public sealed class MullionMergePlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.MullionMerge";

    public static string DisplayName { get; private set; } = "Импост в панель";

    public static string RibbonButtonText { get; private set; } = "Импост\nв панель";

    private static readonly LocalizedText DisplayText = new("Импост в панель", "Mullion to panel");
    private static readonly LocalizedText ButtonText = new("Импост\nв панель", "Mullion\nto panel");
    private static readonly LocalizedText ToolTipText = new(
        "Удаляет внутренний горизонтальный импост и заполняет проём одной панелью нижнего ряда",
        "Removes an interior horizontal mullion and fills the opening with the lower panel");
    private static readonly LocalizedText DescriptionText = new(
        "В витражах выбранного типа находит внутренний горизонтальный импост между нижней стеклянной панелью и верхней заполняющей панелью, удаляет разделяющую линию сетки и расширяет существующую нижнюю панель на весь проём. Наружные габариты витража не меняются.",
        "In curtain walls of the selected type, finds an interior horizontal mullion between the lower glazing panel and the upper infill panel, removes the separating grid line and expands the existing lower panel across the opening. Outer wall dimensions stay unchanged.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        MullionMergeManager.PersistGeometryIfShown();
        try
        {
            Host.TryGetService<ProgressWindowService>()?.Close();
        }
        catch (Exception exception)
        {
            try
            {
                Host.TryGetService<ILogger<MullionMergePlugin>>()
                    ?.LogWarning(exception, "MullionMerge: не удалось закрыть окно прогресса при завершении.");
            }
            catch
            {
                // Diagnostics must not break shutdown.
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
