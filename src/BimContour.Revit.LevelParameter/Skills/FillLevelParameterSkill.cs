using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.LevelParameter.Services;
using BimContour.Revit.Ui.Localization;

namespace BimContour.Revit.LevelParameter.Skills;

/// <summary>
///     Fills the level parameter with the per-document settings the plugin window saves: the
///     parameter name, the level assignments and the excluded categories are the user's, not defaults.
/// </summary>
public sealed class FillLevelParameterSkill : IBimContourSkill
{
    private static readonly LocalizedText NameText = new("Заполнить параметр этаж", "Fill the level parameter");
    private static readonly LocalizedText DescriptionText = new(
        "Заполняет параметр этажа на элементах по сохранённым в документе настройкам плагина: имя параметра, значения уровней и исключённые категории. Изменяет модель; возвращает счётчики применённых, пропущенных и ошибочных элементов.",
        "Fills the level parameter on elements with the plugin settings saved in the document: the parameter name, the level values and the excluded categories. Modifies the model; returns the counts of applied, skipped and failed elements.");

    /// <inheritdoc />
    public string Id => "level.fill";

    /// <inheritdoc />
    public string Plugin => LevelParameterPlugin.DisplayName;

    /// <inheritdoc />
    public string Name => NameText.Resolve(BimContourSkillContext.IsRussian);

    /// <inheritdoc />
    public string Description => DescriptionText.Resolve(BimContourSkillContext.IsRussian);

    /// <inheritdoc />
    public bool IsReadOnly => false;

    /// <inheritdoc />
    public object Execute(UIApplication application, BimContourSkillArguments arguments)
    {
        var document = application.ActiveUIDocument?.Document
                       ?? throw new InvalidOperationException(BimContourSkillContext.Text(
                           "Откройте документ Revit, чтобы заполнить параметр этажа.",
                           "Open a Revit document to fill the level parameter."));

        var settings = new LevelSettingsStore(document).Load()
                       ?? throw new InvalidOperationException(BimContourSkillContext.Text(
                           "Настройки заполнения не сохранены в документе: задайте параметр и уровни в окне плагина и сохраните.",
                           "The fill settings are not saved in the document: set the parameter and the levels in the plugin window and save."));

        var summary = Host.GetService<LevelParameterEngine>().Apply(document, settings);
        return new
        {
            applied = summary.AppliedCount,
            converted = summary.ConvertedCount,
            unchanged = summary.UnchangedCount,
            missingParameter = summary.MissingParameterCount,
            readOnly = summary.ReadOnlyCount,
            failed = summary.FailedCount,
            missingLevels = summary.MissingLevelCount,
            undeterminedLevel = summary.UndeterminedLevelCount,
            notConfigured = summary.NotConfiguredCount,
            fallbackBelow = summary.FallbackBelowCount,
            excluded = summary.ExcludedCount,
            moved = summary.MovedCount,
            documentSaved = summary.DocumentSaved,
            elements = summary.Elements.Count
        };
    }
}
