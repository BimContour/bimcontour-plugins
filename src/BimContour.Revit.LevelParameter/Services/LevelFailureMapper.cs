using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.Services;

/// <summary>
///     Maps the failures Revit raises when the fill transaction commits onto the fill's result rows
///     and its per-level logs: an error turns the row into Failed and moves its write counter, a
///     warning only appends its description to the reason — the status stays. Rows that already
///     carry a reason (type mismatch, read-only) keep it first.
/// </summary>
internal static class LevelFailureMapper
{
    /// <summary>
    ///     Maps the collected failures onto the result rows by element id. Rows with no matching
    ///     failure pass through unchanged.
    /// </summary>
    public static List<ElementResult> Map(
        List<ElementResult> results,
        IReadOnlyList<CollectedFailure> failures,
        IReadOnlyDictionary<long, LevelTarget> targetByElement)
    {
        if (failures.Count == 0) return results;

        var byElementId = new Dictionary<long, List<CollectedFailure>>();
        foreach (var failure in failures)
        {
            if (!byElementId.TryGetValue(failure.ElementId, out var list))
                byElementId[failure.ElementId] = list = new List<CollectedFailure>();
            list.Add(failure);
        }

        var mapped = new List<ElementResult>(results.Count);
        foreach (var row in results)
        {
            if (!byElementId.TryGetValue(row.ElementId, out var matched))
            {
                mapped.Add(row);
                continue;
            }

            var errors = matched.Where(failure => failure.Severity != FailureSeverity.Warning).ToList();
            var reason = FailureCollector.AppendReason(
                row.Reason,
                string.Join("; ", (errors.Count > 0 ? errors : matched)
                    .Select(failure => failure.DescriptionText)
                    .Distinct(StringComparer.Ordinal)));
            if (errors.Count == 0)
            {
                mapped.Add(new ElementResult(row.ElementId, row.Category, row.ElementName, row.Status, row.WrittenValue, reason));
                continue;
            }

            // An error at commit means Revit rejected the write: the row is reported as failed and
            // the write counters follow, so the summary matches the rows.
            if (targetByElement.TryGetValue(row.ElementId, out var target))
                AdjustCounters(target.Counters, row.Status);
            mapped.Add(new ElementResult(row.ElementId, row.Category, row.ElementName, ElementStatus.Failed, row.WrittenValue, reason));
        }

        return mapped;
    }

    /// <summary>
    ///     The collected failure texts per level, for the per-level log; failures on elements
    ///     without a row (excluded, not configured) are not attributed.
    /// </summary>
    public static Dictionary<LevelTarget, List<string>> TextsByTarget(
        IReadOnlyList<CollectedFailure> failures,
        IReadOnlyDictionary<long, LevelTarget> targetByElement)
    {
        var textsByTarget = new Dictionary<LevelTarget, List<string>>();
        foreach (var failure in failures)
        {
            if (!targetByElement.TryGetValue(failure.ElementId, out var target)) continue;
            if (!textsByTarget.TryGetValue(target, out var texts))
                textsByTarget[target] = texts = new List<string>();
            if (!texts.Contains(failure.DescriptionText)) texts.Add(failure.DescriptionText);
        }

        return textsByTarget;
    }

    /// <summary>
    ///     Logs one level's counters and, next to the rejected writes, the failures Revit raised
    ///     for its elements at commit (or on their own when every write itself succeeded).
    /// </summary>
    public static void LogTarget(ILogger<LevelParameterEngine> logger, LevelTarget target, IReadOnlyCollection<string> failureTexts)
    {
        var counters = target.Counters;
        logger.LogInformation(
            "LevelParameter: уровень «{LevelName}» — записано: {Applied}, преобразовано: {Converted}, без изменений: {Unchanged}, только чтение: {ReadOnly}, ошибок: {Failed}, по геометрии: {Moved}.",
            target.Level.Name, counters.Applied, counters.Converted, counters.Unchanged, counters.ReadOnly, counters.Failed, counters.Moved);

        if (target.FailedIds.Count > 0)
            logger.LogInformation(
                "LevelParameter: {Count} записей отклонены (первые id: {Ids}) — значение не подходит под тип параметра или запись запрещена.",
                counters.Failed, string.Join(", ", target.FailedIds));

        if (failureTexts.Count > 0)
            logger.LogInformation(
                "LevelParameter: Revit отклонил или предупредил запись на уровне «{LevelName}»: {Texts}.",
                target.Level.Name, string.Join("; ", failureTexts));
    }

    /// <summary>
    ///     Moves one write's counter when an error at commit turned its row into Failed. Only the
    ///     four write outcomes are counted per target; the skip counters (missing parameter,
    ///     read-only, undetermined level) live on the run totals and stay as they are.
    /// </summary>
    private static void AdjustCounters(FillCounters counters, ElementStatus from)
    {
        switch (from)
        {
            case ElementStatus.Applied:
                counters.Applied--;
                break;
            case ElementStatus.Converted:
                counters.Converted--;
                break;
            case ElementStatus.Unchanged:
                counters.Unchanged--;
                break;
            case ElementStatus.Failed:
                return; // already counted
        }

        counters.Failed++;
    }
}
