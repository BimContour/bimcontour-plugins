using BimContour.Revit.StubCode.Core.Planning;
using BimContour.Revit.StubCode.Core.Results;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.StubCode.Services;

/// <summary>
///     Writes the planned stub code into the element <em>type</em> parameters in one transaction: the
///     type object is shared by its instances, so one write stamps every element of the type. The
///     plan already contains one write per type, so a type is never written twice. A type that cannot
///     be written is recorded through its outcome and logged — one bad type never loses the rest of
///     the run.
/// </summary>
public sealed class StubCodeWriter : IStubCodeWriter
{
    private readonly ILogger<StubCodeWriter> _logger;

    public StubCodeWriter(ILogger<StubCodeWriter> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<long, StubWriteOutcome> Write(
        Document document,
        StubCodePlan plan,
        string parameterName,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (plan is null) throw new ArgumentNullException(nameof(plan));

        var outcomes = new Dictionary<long, StubWriteOutcome>(plan.Writes.Count);
        if (plan.Writes.Count == 0) return outcomes;

        var total = plan.Writes.Count;
        var done = 0;

        using var transaction = new Transaction(document, StubCodeConstants.TransactionName);
        transaction.Start();

        foreach (var write in plan.Writes)
        {
            done++;
            outcomes[write.TypeId] = WriteType(document, write, parameterName);
            progress?.Invoke(new ProgressReport($"Запись кода: {done} из {total}", done, total));
        }

        // The write loop is over: the commit is the last phase, and Revit can surface a warning dialog
        // here — the progress bar must not sit at 100% pretending the run is finished.
        progress?.Invoke(new ProgressReport("Фиксация изменений…", total, total));
        transaction.Commit();

        if (transaction.GetStatus() != TransactionStatus.Committed)
        {
            // Revit resolved a failure with a rollback instead of throwing: every write that had
            // reported success did not persist and becomes a failure. The skip outcomes stay as they
            // were — nothing was written for those types either way.
            _logger.LogWarning("StubCode: транзакция записи откачена Revit — записанные коды не сохранены.");
            foreach (var write in plan.Writes)
            {
                if (outcomes.TryGetValue(write.TypeId, out var outcome)
                    && outcome is StubWriteOutcome.Written or StubWriteOutcome.Overwritten)
                {
                    outcomes[write.TypeId] = StubWriteOutcome.Failed;
                }
            }
        }

        return outcomes;
    }

    /// <summary>
    ///     Writes the code into one type's parameter and classifies the result. The plan action says
    ///     whether an empty parameter is filled or a filled one is overwritten; the actual type-level
    ///     outcome depends on the parameter: missing, read-only or failing <see cref="Parameter.Set" />
    ///     map to their own outcomes instead of the write.
    /// </summary>
    private StubWriteOutcome WriteType(Document document, StubCodeTypeWrite write, string parameterName)
    {
        try
        {
            // On Revit 2022/2023 an id above int32.MaxValue comes out of ToLong() negative and cannot
            // be resolved (GetElement throws for it): such a type cannot be written.
            if (write.TypeId <= 0) return StubWriteOutcome.Failed;

            var type = write.TypeId.ToElementId().ToElementOrDefault<ElementType>(document);
            if (type is null)
            {
                _logger.LogWarning("StubCode: тип {TypeId} не найден в документе.", write.TypeId);
                return StubWriteOutcome.Failed;
            }

            var parameter = type.FindParameter(parameterName);
            if (parameter is null) return StubWriteOutcome.MissingParameter;
            if (parameter.IsReadOnly) return StubWriteOutcome.ReadOnly;

            if (!parameter.Set(write.Code))
            {
                _logger.LogWarning(
                    "StubCode: код «{Code}» не записан в тип {TypeId}.",
                    write.Code,
                    write.TypeId);
                return StubWriteOutcome.Failed;
            }

            return write.Action == StubPlanAction.Overwrite
                ? StubWriteOutcome.Overwritten
                : StubWriteOutcome.Written;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "StubCode: код «{Code}» не записан в тип {TypeId}.",
                write.Code,
                write.TypeId);
            return StubWriteOutcome.Failed;
        }
    }
}
