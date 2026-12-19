using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ParameterManager.Core.Definitions;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ParameterManager.Services;

/// <summary>
///     Computes and applies parameter value transfers. Apply resolves the elements, pairs them and
///     writes every transferable value inside a single transaction, then returns a per-element,
///     per-parameter result.
/// </summary>
public sealed class ParameterTransferEngine
{
    private readonly ILogger<ParameterTransferEngine> _logger;
    private readonly ParameterCatalogService _catalog = new();
    private readonly TransferPairBuilder _pairBuilder;
    private readonly ParameterValueTransfer _transfer = new();

    public ParameterTransferEngine(ILogger<ParameterTransferEngine> logger)
    {
        _logger = logger;
        _pairBuilder = new TransferPairBuilder(new ElementFilterCompiler());
    }

    /// <summary>
    ///     Applies the operation: resolves elements, pairs them and writes every transferable value,
    ///     returning the per-element, per-parameter result.
    /// </summary>
    /// <param name="progress">
    ///     Optional progress sink, invoked after every processed pair. Cheap volatile writes are
    ///     expected on the receiving side: this runs inside the transfer loop.
    /// </param>
    public TransferResult Apply(Document document, TransferOperation operation, Action<ProgressReport>? progress = null)
    {
        var pairs = _pairBuilder.BuildPairs(document, operation);
        var rows = new List<TransferResultRow>();
        var typeIdByTargetElementId = new Dictionary<long, long>();

        _logger.LogInformation(
            "Перенос «{Name}»: режим {Mode}, пар {PairCount}, параметров {ParameterCount}",
            operation.Name, operation.Mode, pairs.Count, operation.Parameters.Count);

        var total = operation.Parameters.Count * pairs.Count;
        var processed = 0;

        var stopwatch = Stopwatch.StartNew();

        // Collects the failures Revit raises while the transaction commits; they are mapped onto
        // the result rows after the commit, so a value Revit rejects at commit time is reported
        // as failed instead of silently looking applied.
        using var failures = new FailureCollector(document.Application);
        using var transaction = new Transaction(document, "ParameterManager: Transfer values");
        transaction.Start();

        foreach (var parameter in operation.Parameters)
        {
            var sourceTypeCache = parameter.SourceFromType ? new SourceTypeParameterCache(document) : null;
            var typeGroups = new Dictionary<long, TypeWriteGroup>();
            var orderedTypeIds = new List<long>();

            foreach (var pair in pairs)
            {
                var row = _transfer.ApplyPairOrDefer(document, pair, parameter, sourceTypeCache, typeGroups, orderedTypeIds);
                if (row is not null) rows.Add(row);

                if (progress is null) continue;
                processed++;
                progress(new ProgressReport($"«{parameter.Source.Name}» → {processed}/{total}", processed, total));
            }

            // Type-bound targets are written once per type after the pair loop; the bar must not
            // sit at 100% pretending the run is over while these writes are still pending.
            for (var index = 0; index < orderedTypeIds.Count; index++)
            {
                var typeId = orderedTypeIds[index];
                var group = typeGroups[typeId];
                rows.AddRange(_transfer.ApplyTypeGroup(document, group.Pairs, parameter, sourceTypeCache, group.TypeParameter));
                foreach (var pair in group.Pairs)
                    typeIdByTargetElementId[pair.TargetElementId] = typeId;

                progress?.Invoke(new ProgressReport(
                    $"«{parameter.Source.Name}» → запись значений в типы {index + 1}/{orderedTypeIds.Count}…", processed, total));
            }
        }

        // The transfer loop is over: the commit is the last phase and Revit can surface a warning
        // dialog here — the bar must not sit at 100% pretending the run is done.
        progress?.Invoke(new ProgressReport("Фиксация изменений…", processed, total));
        transaction.Commit();
        stopwatch.Stop();

        // Revit can resolve a failure with a rollback instead of throwing. The rows would otherwise
        // keep their success statuses, so every row is reported as failed for that reason.
        if (transaction.GetStatus() != TransactionStatus.Committed)
        {
            _logger.LogWarning("Перенос «{Name}»: транзакция откачена Revit — все строки помечены ошибкой.", operation.Name);
            rows = MarkRolledBack(rows);
        }

        rows = MapFailures(rows, failures.Failures, typeIdByTargetElementId);

        var result = new TransferResult(rows);
        _logger.LogInformation(
            "Перенос «{Name}» завершён за {ElapsedMs} мс: применено {Applied}, преобразовано {Converted}, " +
            "без изменений {NoChange}, пропущено {Skipped}, ошибок {Failed}",
            operation.Name, stopwatch.ElapsedMilliseconds, result.AppliedCount, result.ConvertedCount,
            result.NoChangeCount, result.SkippedCount, result.FailedCount);
        return result;
    }

    /// <summary>
    ///     Turns every result row into a failure after Revit rolled the commit back: none of the
    ///     writes persisted, so no row may keep its success status.
    /// </summary>
    private static List<TransferResultRow> MarkRolledBack(List<TransferResultRow> rows)
    {
        var rolledBack = new List<TransferResultRow>(rows.Count);
        foreach (var row in rows)
            rolledBack.Add(new TransferResultRow(
                row.SourceElementId,
                row.SourceName,
                row.TargetElementId,
                row.TargetName,
                row.ParameterName,
                TransferStatus.Failed,
                "Транзакция откачена Revit"));

        return rolledBack;
    }

    /// <summary>
    ///     Maps the failures Revit raised at commit onto the result rows by their source/target
    ///     element ids. An error turns the row into Failed, a warning only appends its description
    ///     to the reason — the status stays, so a warning never pretends the write did not happen.
    ///     Rows that already carry a reason (conversion failures) keep it first.
    /// </summary>
    private static List<TransferResultRow> MapFailures(
        List<TransferResultRow> rows,
        IReadOnlyList<CollectedFailure> failures,
        IReadOnlyDictionary<long, long> typeIdByTargetElementId)
    {
        if (failures.Count == 0) return rows;

        var byElementId = new Dictionary<long, List<CollectedFailure>>();
        foreach (var failure in failures)
        {
            if (!byElementId.TryGetValue(failure.ElementId, out var list))
                byElementId[failure.ElementId] = list = new List<CollectedFailure>();
            list.Add(failure);
        }

        var mapped = new List<TransferResultRow>(rows.Count);
        foreach (var row in rows)
        {
            var matched = MatchedFailures(row, byElementId, typeIdByTargetElementId);
            if (matched.Count == 0)
            {
                mapped.Add(row);
                continue;
            }

            var errors = matched.Where(failure => failure.Severity != FailureSeverity.Warning).ToList();
            var reason = FailureCollector.AppendReason(row.Reason, Texts(errors.Count > 0 ? errors : matched));
            var status = errors.Count > 0 ? TransferStatus.Failed : row.Status;
            mapped.Add(new TransferResultRow(
                row.SourceElementId,
                row.SourceName,
                row.TargetElementId,
                row.TargetName,
                row.ParameterName,
                status,
                reason));
        }

        return mapped;
    }

    private static List<CollectedFailure> MatchedFailures(
        TransferResultRow row,
        IReadOnlyDictionary<long, List<CollectedFailure>> byElementId,
        IReadOnlyDictionary<long, long> typeIdByTargetElementId)
    {
        var matched = new List<CollectedFailure>(2);
        if (byElementId.TryGetValue(row.TargetElementId, out var targetFailures)) matched.AddRange(targetFailures);
        if (row.SourceElementId != row.TargetElementId
            && byElementId.TryGetValue(row.SourceElementId, out var sourceFailures))
            matched.AddRange(sourceFailures);

        // A type-parameter write fails at commit on the type element, not on the instances; map
        // such failures onto the rows of the type's group.
        if (typeIdByTargetElementId.TryGetValue(row.TargetElementId, out var typeId)
            && byElementId.TryGetValue(typeId, out var typeFailures))
            matched.AddRange(typeFailures);
        return matched;
    }

    private static string Texts(IReadOnlyList<CollectedFailure> failures) =>
        string.Join("; ", failures.Select(failure => failure.DescriptionText).Distinct(StringComparer.Ordinal));

    /// <summary>
    ///     Lists the model categories available to the filter builder, as portable
    ///     <c>BuiltInCategory</c> names plus localized display names.
    /// </summary>
    public IReadOnlyList<CategoryOption> ListCategories() => _catalog.ListCategories();

    /// <summary>
    ///     Lists the names of parameters available in the document: shared/project parameters from the
    ///     bindings plus instance and type parameters gathered from model instances and their types.
    /// </summary>
    public IReadOnlyList<string> ListParameterNames(Document document) => _catalog.ListParameterNames(document);

    /// <summary>
    ///     Lists the names offered by the element filter builder: shared/project parameters from the
    ///     bindings plus the basics (name, category, comments, mark). Unlike
    ///     <see cref="ListParameterNames" /> it does not scan model instances, so the list stays
    ///     short even in large models.
    /// </summary>
    public IReadOnlyList<string> ListFilterParameterNames(Document document) =>
        _catalog.ListFilterParameterNames(document);
}
