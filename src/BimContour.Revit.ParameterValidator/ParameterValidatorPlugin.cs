using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ParameterValidator;

/// <summary>
///     ParameterValidator plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly with Revit.
/// </summary>
[UsedImplicitly]
public class ParameterValidatorPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.ParameterValidator";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Parameter Validator";

    /// <summary>
    ///     Localized ribbon button label. DisplayName stays single-line: the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Parameter Validator";

    private static readonly LocalizedText DisplayText = new("Валидатор параметров", "Parameter Validator");
    private static readonly LocalizedText ButtonText = new("Валидатор\nпараметров", "Parameter\nValidator");
    private static readonly LocalizedText ToolTipText = new(
        "Проверяет заполнение параметров по таблице заполнения BIM-модели",
        "Validates parameter fill against the BIM fill table");
    private static readonly LocalizedText DescriptionText = new(
        "Анализирует модель по таблице заполнения BIM-модели: код классификатора, обязательные параметры и допустимые значения. Показывает отчёт с диаграммами и списком элементов.",
        "Analyzes the model against the BIM fill table: the classifier code, the required parameters and the allowed values. Shows a report with charts and the element list.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        ParameterValidatorManager.PersistGeometryIfShown();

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
                Host.TryGetService<ILogger<ParameterValidatorPlugin>>()
                    ?.LogWarning(exception, "ParameterValidator: не удалось закрыть окно прогресса при завершении.");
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
