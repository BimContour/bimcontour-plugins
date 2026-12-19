using System;
using System.Linq;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Tep.Core.Settings;
using BimContour.Revit.Tep.Services;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.Tep.Skills;

/// <summary>
///     Runs the TEP calculation of the «Расчёт» tab: the same runner, settings and warnings, exposed
///     as an MCP tool. The run builds its check geometry in the model, so it is not read-only.
/// </summary>
public sealed class CalculateTepSkill : IBimContourSkill
{
    private static readonly LocalizedText NameText = new("Рассчитать ТЭП", "Calculate TEP");
    private static readonly LocalizedText DescriptionText = new(
        "Считает ТЭП по активной модели и её загруженным связям с сохранёнными настройками плагина и возвращает значения по позициям. Строит проверочные элементы в модели, поэтому требует подтверждения и изменяет документ.",
        "Calculates TEP from the active model and its loaded links with the plugin's saved settings and returns the value of every position. Builds check elements in the model, so it needs the confirmation and modifies the document.");

    /// <inheritdoc />
    public string Id => "tep.calculate";

    /// <inheritdoc />
    public string Plugin => TepPlugin.DisplayName;

    /// <inheritdoc />
    public string Name => NameText.Resolve(BimContourSkillContext.IsRussian);

    /// <inheritdoc />
    public string Description => DescriptionText.Resolve(BimContourSkillContext.IsRussian);

    /// <inheritdoc />
    public bool IsReadOnly => false;

    /// <inheritdoc />
    public object Execute(UIApplication application, BimContourSkillArguments arguments)
    {
        var uiDocument = application.ActiveUIDocument
                         ?? throw new InvalidOperationException(BimContourSkillContext.Text(
                             "Откройте документ Revit, чтобы рассчитать ТЭП.",
                             "Open a Revit document to calculate TEP."));

        TepSettings settings = Host.GetService<JsonSettingsStore<AppSettings>>().Load().Tep;
        var result = Host.GetService<TepCalculationRunner>().Run(uiDocument, settings);
        var report = result.Report;

        return new
        {
            corpus = result.Corpus,
            durationSeconds = Math.Round(result.Duration.TotalSeconds, 1),
            calculated = report.CalculatedCount,
            notCalculated = report.NotCalculatedCount,
            validation = result.ValidationSummary,
            warnings = result.Warnings,
            positions = report.Positions.Select(position => new
            {
                id = position.Position.Id,
                title = position.Position.Title,
                method = position.MethodDisplayName,
                value = position.ValueText,
                status = position.StatusText
            })
        };
    }
}
