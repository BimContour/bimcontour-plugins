using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.ParameterValidator.Services;
using BimContour.Revit.Ui.Localization;

namespace BimContour.Revit.ParameterValidator.Skills;

/// <summary>
///     Runs the parameter validation of the «Отчёт» tab: the settings are the per-document ones the
///     plugin window saves, so the table path and the excluded categories are exactly the user's.
/// </summary>
public sealed class ValidateParametersSkill : IBimContourSkill
{
    private static readonly LocalizedText NameText = new("Проверить параметры", "Validate parameters");
    private static readonly LocalizedText DescriptionText = new(
        "Проверяет коды и обязательные параметры элементов по таблице КС из сохранённых настроек плагина. Возвращает сводку по статусам, предупреждения и самые частые пропущенные параметры.",
        "Validates element codes and required parameters against the classifier table from the plugin's saved settings. Returns per-status counts, warnings and the most frequent missing parameters.");

    /// <inheritdoc />
    public string Id => "parameters.validate";

    /// <inheritdoc />
    public string Plugin => ParameterValidatorPlugin.DisplayName;

    /// <inheritdoc />
    public string Name => NameText.Resolve(BimContourSkillContext.IsRussian);

    /// <inheritdoc />
    public string Description => DescriptionText.Resolve(BimContourSkillContext.IsRussian);

    /// <inheritdoc />
    public bool IsReadOnly => true;

    /// <inheritdoc />
    public object Execute(UIApplication application, BimContourSkillArguments arguments)
    {
        var document = application.ActiveUIDocument?.Document
                       ?? throw new InvalidOperationException(BimContourSkillContext.Text(
                           "Откройте документ Revit, чтобы проверить параметры.",
                           "Open a Revit document to validate parameters."));

        var settings = new ValidationSettingsStore(document).Load()
                       ?? throw new InvalidOperationException(BimContourSkillContext.Text(
                           "Настройки проверки не сохранены: укажите таблицу КС в окне плагина и сохраните настройки.",
                           "Validation settings are not saved: set the classifier table in the plugin window and save the settings."));

        var result = Host.GetService<ValidationService>().Analyze(document, settings, progress: null);
        var summary = result.Summary;

        return new
        {
            table = result.TablePath,
            total = summary.Total,
            statuses = summary.StatusCounts.ToDictionary(
                pair => pair.Key.ToString(),
                pair => pair.Value,
                StringComparer.Ordinal),
            excluded = result.ExcludedCount,
            warnings = result.Warnings,
            missingParameters = summary.TopMissingParameters.Select(parameter => new
            {
                name = parameter.ParameterName,
                count = parameter.Count
            })
        };
    }
}
