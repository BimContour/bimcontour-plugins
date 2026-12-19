using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     The batch half of <see cref="ScheduleCreatorService" />: the existing-name bookkeeping shared
///     by the code and category runs and the single transaction group / transaction that wraps one
///     creation run.
/// </summary>
public sealed partial class ScheduleCreatorService
{
    /// <summary>
    ///     The names of the regular schedules already present in the document. A titleblock revision
    ///     schedule shares the view schedule type but never collides with a created name.
    /// </summary>
    private static HashSet<string> CollectExistingNames(Document document)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var schedule in document.CollectElements().OfClass<ViewSchedule>().ToElements())
        {
            if (schedule is not ViewSchedule { IsTitleblockRevisionSchedule: false } regularSchedule) continue;
            names.Add(regularSchedule.Name);
        }

        return names;
    }

    /// <summary>
    ///     Reserves a schedule name for the batch: returns <see langword="null" /> when the name is
    ///     taken and skipping is enabled, otherwise the requested name or its numeric-suffix copy —
    ///     a taken name would make <see cref="Element.Name" /> throw.
    /// </summary>
    private static string? ReserveName(string requestedName, bool skipExisting, HashSet<string> existingNames)
    {
        if (skipExisting)
        {
            if (existingNames.Contains(requestedName)) return null;
            existingNames.Add(requestedName);
            return requestedName;
        }

        var name = requestedName;
        var suffix = 2;
        while (existingNames.Contains(name))
            name = $"{requestedName} ({suffix++})";

        existingNames.Add(name);
        return name;
    }

    /// <summary>
    ///     Commits the batch. The creation loop is over: the commit is the last phase and Revit can
    ///     surface a warning dialog here — the progress bar must not sit at 100% pretending the run
    ///     is done. A failed or rolled-back commit drops the whole batch, so every created outcome
    ///     becomes a failure.
    /// </summary>
    private static void CommitBatch(
        Transaction transaction,
        TransactionGroup transactionGroup,
        IList<ScheduleOutcome> outcomes,
        Action<string, int, int>? report,
        int total)
    {
        try
        {
            report?.Invoke("Фиксация изменений…", total, total);
            transaction.Commit();
            if (transaction.GetStatus() != TransactionStatus.Committed)
                throw new InvalidOperationException("Revit откатил транзакцию создания спецификаций.");

            transactionGroup.Assimilate();
        }
        catch (Exception exception)
        {
            for (var index = 0; index < outcomes.Count; index++)
            {
                if (outcomes[index].Status != ScheduleOutcomeStatus.Created) continue;

                outcomes[index] = new ScheduleOutcome(outcomes[index].Name, ScheduleOutcomeStatus.Failed,
                    "Revit откатил транзакцию создания спецификаций: " + exception.Message);
            }
        }
    }
}
