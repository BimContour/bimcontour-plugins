using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.SectionParameter.Core.Definitions;

namespace BimContour.Revit.SectionParameter.ViewModels;

/// <summary>
///     Formats the status summaries of the «Виды проверки» commands.
/// </summary>
internal static class CheckViewSummary
{
    /// <summary>
    ///     Whether the outcomes report something that needs the user's attention: failures and
    ///     views created without a filter.
    /// </summary>
    public static bool HasProblems(IReadOnlyList<CheckViewOutcome> outcomes) =>
        outcomes.Any(outcome => IsProblem(outcome.Status));

    /// <summary>
    ///     The «Создать вид» summary with the reasons of the problematic rows.
    /// </summary>
    public static string FormatCreate(IReadOnlyList<CheckViewOutcome> outcomes)
    {
        var parts = new List<string>
        {
            $"Создано: {outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Created)}",
            $"уже существовали: {outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.AlreadyExists)}",
            $"без фильтра: {outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.CreatedWithoutFilter)}",
            $"ошибок: {outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Failed)}"
        };

        var reasons = outcomes
            .Where(outcome => outcome.Message.Length > 0 && IsProblem(outcome.Status))
            .Select(outcome => outcome.Message)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (reasons.Count > 0)
            parts.Add("причины: " + string.Join("; ", reasons));

        return string.Join(", ", parts) + ".";
    }

    /// <summary>
    ///     The «Открыть вид» summary.
    /// </summary>
    public static string FormatOpen(IReadOnlyList<CheckViewOutcome> outcomes) =>
        $"Открыто: {outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Opened)}, "
        + $"отсутствуют: {outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Missing)}, "
        + $"ошибок: {outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Failed)}.";

    private static bool IsProblem(CheckViewOutcomeStatus status) =>
        status is CheckViewOutcomeStatus.CreatedWithoutFilter or CheckViewOutcomeStatus.Failed;
}
