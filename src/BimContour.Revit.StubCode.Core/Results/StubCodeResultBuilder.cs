using System;
using System.Collections.Generic;
using BimContour.Revit.StubCode.Core.Planning;

namespace BimContour.Revit.StubCode.Core.Results;

/// <summary>
///     Turns the raw write outcomes reported by the Revit layer into the results table: one status and
///     one message per planned element. The status is taken from the type write — all elements of a
///     type share the same parameter and therefore the same outcome.
/// </summary>
public static class StubCodeResultBuilder
{
    private const string MissingOutcomeMessage = "Тип не записан.";
    private const string FailedMessage = "Не удалось записать параметр типа.";
    private const string ReadOnlyMessage = "Параметр типа доступен только для чтения.";
    private const string MissingParameterMessage = "У типа нет параметра кода.";
    private const string EmptyCodeMessage = "Код был пуст.";

    /// <summary>Builds the run result of the plan.</summary>
    /// <param name="plan">The write plan that was executed.</param>
    /// <param name="outcomes">The raw outcome of every type write, keyed by the type id.</param>
    /// <returns>The run result with one row per planned element and the summary.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan" /> or <paramref name="outcomes" /> is <see langword="null" />.</exception>
    public static StubRunResult Build(StubCodePlan plan, IReadOnlyDictionary<long, StubWriteOutcome> outcomes)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));
        if (outcomes is null) throw new ArgumentNullException(nameof(outcomes));

        var rows = new List<StubResultRow>(plan.Rows.Count);
        foreach (var row in plan.Rows)
        {
            var candidate = row.Candidate;

            if (row.Action == StubPlanAction.Write || row.Action == StubPlanAction.Overwrite)
            {
                if (!outcomes.TryGetValue(candidate.TypeId, out var outcome))
                {
                    rows.Add(new StubResultRow(row, StubResultStatus.Failed, MissingOutcomeMessage));
                    continue;
                }

                var status = MapStatus(row.Action, outcome);
                rows.Add(new StubResultRow(row, status, MessageFor(status, candidate.CurrentCode)));
                continue;
            }

            var planStatus = row.Action == StubPlanAction.Unchanged
                ? StubResultStatus.Unchanged
                : row.Action == StubPlanAction.KeepExisting
                    ? StubResultStatus.KeepExisting
                    : StubResultStatus.ReadOnly;

            rows.Add(new StubResultRow(row, planStatus, MessageFor(planStatus, candidate.CurrentCode)));
        }

        return StubRunResult.From(plan, rows);
    }

    private static StubResultStatus MapStatus(StubPlanAction action, StubWriteOutcome outcome)
    {
        switch (outcome)
        {
            case StubWriteOutcome.Failed:
                return StubResultStatus.Failed;
            case StubWriteOutcome.ReadOnly:
                return StubResultStatus.ReadOnly;
            case StubWriteOutcome.MissingParameter:
                return StubResultStatus.MissingParameter;
            case StubWriteOutcome.Written when action == StubPlanAction.Write:
                return StubResultStatus.Written;
            case StubWriteOutcome.Overwritten when action == StubPlanAction.Overwrite:
                return StubResultStatus.Overwritten;
            default:
                return StubResultStatus.Failed;
        }
    }

    private static string? MessageFor(StubResultStatus status, string? currentCode)
    {
        switch (status)
        {
            case StubResultStatus.Written:
                return null;
            case StubResultStatus.Overwritten:
                return string.IsNullOrWhiteSpace(currentCode) ? EmptyCodeMessage : $"Код был «{currentCode}».";
            case StubResultStatus.KeepExisting:
                return $"Код уже заполнен: «{currentCode}».";
            case StubResultStatus.Failed:
                return FailedMessage;
            case StubResultStatus.ReadOnly:
                return ReadOnlyMessage;
            case StubResultStatus.MissingParameter:
                return MissingParameterMessage;
            default:
                return null;
        }
    }
}
