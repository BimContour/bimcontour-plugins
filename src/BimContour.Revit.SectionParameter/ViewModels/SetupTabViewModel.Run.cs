using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SectionParameter.ViewModels;

/// <summary>
///     The fill run of the «Настройка» tab: builds the settings from the tab's live state and runs
///     the engine on the Revit thread under the progress window.
/// </summary>
public sealed partial class SetupTabViewModel
{
    /// <summary>
    ///     Validates the tab's state, runs the fill and feeds the results table.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void RunFill()
    {
        var uiApplication = _uiApplication;
        if (uiApplication is null) return;

        var settings = BuildSettings();
        var validationMessage = Validate(settings);
        if (validationMessage is not null)
        {
            SetStatus(validationMessage, StatusMessageType.Error);
            return;
        }

        IsBusy = true;
        _progress.Show("Заполнение параметра секции", uiApplication.MainWindowHandle);
        _revit.Post(() =>
        {
            try
            {
                if (uiApplication.ActiveUIDocument is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus("Откройте документ, чтобы заполнить параметр секции.", StatusMessageType.Error));
                    return;
                }

                var document = uiApplication.ActiveUIDocument.Document;
                var summary = _engine.Apply(document, settings, _progress.Report);

                _dispatcher.InvokeIfNeeded(() =>
                {
                    SetStatus(FormatSummary(summary), HasProblems(summary) ? StatusMessageType.Error : StatusMessageType.Info);
                    _results.SetResults(summary.Elements, document);
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to apply the section fill.");
                _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось применить: {exception.Message}", StatusMessageType.Error));
            }
            finally
            {
                // The modal notifications can only be shown after the progress window is closed.
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    /// <summary>
    ///     The pre-run checks: the parameter and at least one included form. Form names come from
    ///     the document, so every included form always has one.
    /// </summary>
    private static string? Validate(SectionParameterSettings settings)
    {
        if (settings.TargetParameterName.Length == 0)
            return "Укажите параметр секции на вкладке «Настройка».";

        if (settings.FormAssignments.Count == 0)
            return "В документе нет форм — постройте их кнопкой «Построить формы».";

        if (!settings.FormAssignments.Any(assignment => assignment.IsIncluded))
            return "Отметьте хотя бы одну форму на вкладке «Настройка».";

        return null;
    }

    /// <summary>
    ///     Whether the summary reports something that needs the user's attention: failures and
    ///     skipped elements. A fully clean run — everything applied or already correct — stays
    ///     informational.
    /// </summary>
    private static bool HasProblems(SectionFillSummary summary) =>
        summary.FailedCount > 0
        || summary.MissingParameterCount > 0
        || summary.ReadOnlyCount > 0
        || summary.MissingFormCount > 0;

    private static string FormatSummary(SectionFillSummary summary)
    {
        var parts = new List<string>
        {
            $"Записано: {summary.AppliedCount}",
            $"без изменений: {summary.UnchangedCount}",
            $"в нескольких формах (выбрана нижняя): {summary.MultipleFormsResolvedCount}",
            $"без параметра: {summary.MissingParameterCount}",
            $"только чтение: {summary.ReadOnlyCount}",
            $"ошибок: {summary.FailedCount}"
        };
        if (summary.ConvertedCount > 0)
            parts.Insert(1, $"преобразовано: {summary.ConvertedCount}");
        if (summary.MissingFormCount > 0)
            parts.Add($"форм не найдено: {summary.MissingFormCount}");
        if (summary.NotInAnyFormCount > 0)
            parts.Add($"не в форме: {summary.NotInAnyFormCount}");
        if (summary.ExcludedCount > 0)
            parts.Add($"исключено: {summary.ExcludedCount}");

        var message = string.Join(", ", parts) + ".";
        if (!summary.DocumentSaved)
            message += " Документ не сохранён — сохраните его вручную, иначе настройки потеряются при закрытии.";

        return message;
    }
}
