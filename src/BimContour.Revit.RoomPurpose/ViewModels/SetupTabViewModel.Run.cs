using System;
using System.Collections.Generic;
using BimContour.Revit.RoomPurpose.Core.Definitions;
using BimContour.Revit.RoomPurpose.Core.Rules;
using BimContour.Revit.RoomPurpose.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.RoomPurpose.ViewModels;

/// <summary>
///     The fill run of the «Настройка» tab: builds the settings from the tab's live state and runs
///     the engine on the Revit thread under the progress window.
/// </summary>
public sealed partial class SetupTabViewModel
{
    /// <summary>
    ///     Validates the tab's state, runs the fill and feeds the results table.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanEditRules))]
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

        // The tab's live state belongs to one document; its identity key was computed when the
        // window bound, so the run guard on the Revit thread compares plain strings.
        var attachedDocumentKey = _attachedDocumentKey;
        if (attachedDocumentKey is null)
        {
            SetStatus("Откройте документ, чтобы заполнить параметр.", StatusMessageType.Error);
            return;
        }

        IsBusy = true;
        _progress.Show("Заполнение типа помещения", uiApplication.MainWindowHandle);
        _revit.Post(() =>
        {
            try
            {
                // The user may have switched documents while the window stayed open: the settings
                // were built for the previous one and must not be applied (and stored) elsewhere.
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null
                    || !string.Equals(DocumentIdentity.Key(document), attachedDocumentKey, StringComparison.Ordinal))
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(
                        "Настройки относятся к другому документу — откройте окно заново, чтобы привязать его к активному документу.",
                        StatusMessageType.Error));
                    return;
                }

                var summary = _engine.Apply(document, settings, _progress.Report);

                _dispatcher.InvokeIfNeeded(() =>
                {
                    SetStatus(FormatSummary(summary), HasProblems(summary) ? StatusMessageType.Error : StatusMessageType.Info);
                    _results.SetResults(summary.Elements, document);
                    FillCompleted?.Invoke();
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to apply the room purpose fill.");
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
    ///     The pre-run checks: the target parameter, a complete door filter and no half-edited rule
    ///     rows.
    /// </summary>
    private static string? Validate(PurposeRuleSet settings) =>
        RoomPurposeValidation.ValidateSettings(settings) ?? RoomPurposeValidation.ValidateRules(settings.Rules);

    /// <summary>
    ///     Whether the summary reports something that needs the user's attention: failures and
    ///     skipped doors. A fully clean run — everything applied or already correct — stays
    ///     informational.
    /// </summary>
    private static bool HasProblems(RoomFillSummary summary) =>
        summary.FailedCount > 0
        || summary.MissingParameterCount > 0
        || summary.ReadOnlyCount > 0;

    private static string FormatSummary(RoomFillSummary summary)
    {
        var parts = new List<string>
        {
            $"Записано: {summary.AppliedCount}",
            $"без изменений: {summary.UnchangedCount}",
            $"без параметра: {summary.MissingParameterCount}",
            $"только чтение: {summary.ReadOnlyCount}",
            $"ошибок: {summary.FailedCount}"
        };
        if (summary.ExcludedCount > 0)
            parts.Add($"исключено фильтром: {summary.ExcludedCount}");

        var message = string.Join(", ", parts) + ".";
        if (!summary.DocumentSaved)
            message += " Документ не сохранён — сохраните его вручную, иначе настройки потеряются при закрытии.";

        return message;
    }
}
