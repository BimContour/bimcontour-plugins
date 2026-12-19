using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     Marks the element types the collection excluded from the AI automatically with the stub code
///     («999») in one <see cref="CodeWriter" /> transaction. The rules decide the exclusion on the
///     Revit thread while the snapshot is collected; a type that already carries the stub is not
///     written again, so a repeated collection does not touch the model. The stub overwrites the
///     type's current code and never creates type duplicates — the excluded elements are auxiliary
///     by definition, exactly like the categories the user excluded.
/// </summary>
public sealed class ExcludedElementService
{
    private readonly CodeWriter _writer;
    private readonly ILogger<ExcludedElementService> _logger;

    public ExcludedElementService(CodeWriter writer, ILogger<ExcludedElementService> logger)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Writes the stub code into the excluded types that do not carry it yet. The caller guarantees
    ///     the Revit thread; the write is one transaction. A type the Revit layer fails to write is
    ///     counted and logged, never thrown.
    /// </summary>
    public AutoExclusionOutcome Apply(
        Document document,
        IReadOnlyList<ExcludedTypeSnapshot> excludedTypes,
        string parameterName)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (excludedTypes is null) throw new ArgumentNullException(nameof(excludedTypes));

        var excludedInstances = 0;
        var alreadyStub = 0;
        var targets = new List<StubCodeTarget>(excludedTypes.Count);

        foreach (var type in excludedTypes)
        {
            excludedInstances += type.InstanceCount;

            if (type.Reason == ElementExclusionReason.AlreadyStub)
            {
                alreadyStub++;
                continue;
            }

            targets.Add(new StubCodeTarget(
                type.Descriptor.ElementId,
                type.Descriptor.TypeId,
                type.Descriptor.TypeElementId,
                type.Descriptor.CurrentTypeCode));
        }

        if (targets.Count == 0)
            return new AutoExclusionOutcome(excludedTypes.Count, excludedInstances, 0, alreadyStub, 0);

        var plan = StubCodePlanner.Build(targets);

        // Every target is a distinct type, so a planned row left «Unchanged» means the stub was
        // already there when the snapshot was collected — the write pass has nothing to do.
        var applied = plan.TypeWrites.Count == 0 ? null : _writer.Apply(document, plan, parameterName);

        var marked = 0;
        var unchanged = 0;
        var failed = 0;
        var rows = applied?.RowOutcomes
            ?? plan.Rows.Select(row => (row.ElementId, row.Status, (string?)null)).ToList();

        foreach (var (_, status, _) in rows)
        {
            switch (status)
            {
                case WriteStatus.WrittenToType:
                    marked++;
                    break;
                case WriteStatus.Unchanged:
                    unchanged++;
                    break;
                case WriteStatus.Failed:
                case WriteStatus.NoAssignment:
                    failed++;
                    break;
            }
        }

        var outcome = new AutoExclusionOutcome(
            excludedTypes.Count, excludedInstances, marked, alreadyStub + unchanged, failed);

        Log(outcome, applied?.TypesWritten ?? 0);
        return outcome;
    }

    private void Log(AutoExclusionOutcome outcome, int typesWritten)
    {
        if (outcome.FailedTypes > 0)
        {
            _logger.LogWarning(
                "AssignerClass: код {Code} не записан {Failed} типам автоисключений (записано типов {Types}).",
                StubCodePlanner.DefaultCode,
                outcome.FailedTypes,
                typesWritten);
            return;
        }

        _logger.LogInformation(
            "AssignerClass: автоисключения — типов {Excluded} ({Instances} элем.), код {Code} записан {Marked} типам, уже был у {Already}.",
            outcome.ExcludedTypes,
            outcome.ExcludedInstances,
            StubCodePlanner.DefaultCode,
            outcome.MarkedTypes,
            outcome.AlreadyStubTypes);
    }
}
