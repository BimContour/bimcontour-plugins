using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     Applies an assignment configuration: resolves the filter, writes every rule's constant value
///     into every matched element (or its type, once per type) and stores the configuration back into
///     the document — all inside a single transaction. Commit-time failures are mapped onto the result
///     rows after the fact.
/// </summary>
public sealed class FilterAssignerEngine
{
    private const string TransactionName = "FilterAssigner: Назначение параметров";

    private readonly ILogger<FilterAssignerEngine> _logger;
    private readonly ElementFilterResolver _resolver;
    private readonly ConstantValueWriter _writer;
    private readonly DocumentSettingsStore _settingsStore;

    public FilterAssignerEngine(
        ILogger<FilterAssignerEngine> logger,
        ElementFilterResolver resolver,
        ConstantValueWriter writer,
        DocumentSettingsStore settingsStore)
    {
        _logger = logger;
        _resolver = resolver;
        _writer = writer;
        _settingsStore = settingsStore;
    }

    /// <summary>
    ///     Applies the configuration. Throws <see cref="InvalidOperationException" /> when the filter
    ///     itself cannot be resolved (for example, a rule names a parameter that exists nowhere in the
    ///     document): writing values against an unknown set would be dangerous, so the window reports
    ///     the text instead of running a partial assignment.
    /// </summary>
    public AssignmentResult Apply(
        Document document,
        AssignmentConfiguration configuration,
        AppSettings settings,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var resolution = _resolver.Resolve(document, configuration);
        if (resolution.Warning is not null) throw new InvalidOperationException(resolution.Warning);

        var elements = resolution.Elements;
        var rows = new List<AssignmentResultRow>();
        var typeIdByElementId = new Dictionary<long, long>();
        using var failures = new FailureCollector(document.Application);
        using var transaction = new Transaction(document, TransactionName);
        transaction.Start();

        foreach (var rule in configuration.Rules)
        {
            if (rule.TargetKind == TargetKind.Type)
                ApplyTypeRule(document, elements, rule, settings, rows, progress, typeIdByElementId);
            else
                ApplyInstanceRule(elements, rule, settings, rows, progress);
        }

        // The configuration lives inside the document, so it is stored in the same transaction as
        // the writes: a rollback drops both. A storage failure must not lose the writes.
        try
        {
            if (!_settingsStore.Save(document, configuration))
                _logger.LogWarning("FilterAssigner: конфигурация не сохранена в документе.");
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "FilterAssigner: не удалось сохранить конфигурацию в документе.");
        }

        // The write loops are over: the commit is the last phase and Revit can surface a warning
        // dialog here — the bar must not sit at 100% pretending the run is done.
        progress?.Invoke(new ProgressReport("Фиксация изменений…", elements.Count, elements.Count));
        transaction.Commit();

        // Revit can resolve a failure with a rollback instead of throwing: nothing persisted, so no
        // row may keep a success status.
        var committed = transaction.GetStatus() == TransactionStatus.Committed;
        if (!committed)
        {
            _logger.LogWarning("FilterAssigner: транзакция назначения откачена Revit — результаты помечены ошибкой.");
            rows = MarkRolledBack(rows);
        }

        rows = FilterAssignerFailureMapper.Map(rows, failures.Failures, typeIdByElementId);

        // TotalMatched is the filter's match count before the excluded categories are removed.
        var result = new AssignmentResult(rows, elements.Count + resolution.ExcludedCount, resolution.ExcludedCount);
        _logger.LogInformation(
            "FilterAssigner: назначение завершено — элементов: {Total}, записано: {Applied}, преобразовано: {Converted}, без изменений: {Unchanged}, в тип: {WrittenToType}, без параметра: {MissingParameter}, только чтение: {ReadOnly}, ошибок: {Failed}, исключено: {Excluded}.",
            result.TotalMatched, result.AppliedCount, result.ConvertedCount, result.UnchangedCount,
            result.WrittenToTypeCount, result.MissingParameterCount, result.ReadOnlyCount,
            result.FailedCount, result.ExcludedCount);

        return result;
    }

    private void ApplyInstanceRule(
        IReadOnlyList<Element> elements,
        AssignmentRule rule,
        AppSettings settings,
        List<AssignmentResultRow> rows,
        Action<ProgressReport>? progress)
    {
        var total = elements.Count;
        var processed = 0;
        foreach (var element in elements)
        {
            processed++;
            try
            {
                rows.Add(_writer.Apply(
                    element,
                    rule.TargetParameterName,
                    rule.ConstantValue,
                    TargetKind.Instance,
                    settings.OverwriteExistingValues));
            }
            catch (Exception exception)
            {
                rows.Add(CreateRow(element, rule.TargetParameterName, AssignmentStatus.Failed, exception.Message));
            }

            ReportProgress(progress, rule.TargetParameterName, processed, total);
        }
    }

    /// <summary>
    ///     Writes a type rule once per element type: the type object is shared, so one write changes
    ///     every instance. The first element of a group reports the real outcome; when the write
    ///     actually happened, the rest of the group is reported as <see cref="AssignmentStatus.WrittenToType" />.
    ///     When nothing was written (unchanged, read-only, missing or failed), the whole group reports
    ///     that same outcome.
    /// </summary>
    private void ApplyTypeRule(
        Document document,
        IReadOnlyList<Element> elements,
        AssignmentRule rule,
        AppSettings settings,
        List<AssignmentResultRow> rows,
        Action<ProgressReport>? progress,
        Dictionary<long, long> typeIdByElementId)
    {
        var groups = new Dictionary<ElementId, List<Element>>();
        var processed = 0;

        foreach (var element in elements)
        {
            var typeId = element.GetTypeId();
            if (typeId is null || typeId == ElementId.InvalidElementId)
            {
                rows.Add(CreateRow(element, rule.TargetParameterName, AssignmentStatus.MissingParameter, "Нет типа"));
                processed++;
                ReportProgress(progress, rule.TargetParameterName, processed, elements.Count);
                continue;
            }

            if (!groups.TryGetValue(typeId, out var group))
                groups[typeId] = group = new List<Element>();
            group.Add(element);
        }

        foreach (var pair in groups)
        {
            ApplyTypeGroup(document, pair.Key, pair.Value, rule, settings, rows, typeIdByElementId);
            processed += pair.Value.Count;
            ReportProgress(progress, rule.TargetParameterName, processed, elements.Count);
        }
    }

    private void ApplyTypeGroup(
        Document document,
        ElementId typeId,
        List<Element> group,
        AssignmentRule rule,
        AppSettings settings,
        List<AssignmentResultRow> rows,
        Dictionary<long, long> typeIdByElementId)
    {
        var typeName = typeId.ToElement<Element>(document)?.Name ?? typeId.ToString();
        var typeValue = typeId.ToLong();
        foreach (var element in group)
            typeIdByElementId[element.Id.ToLong()] = typeValue;

        AssignmentResultRow first;
        try
        {
            first = _writer.Apply(
                group[0],
                rule.TargetParameterName,
                rule.ConstantValue,
                TargetKind.Type,
                settings.OverwriteExistingValues);
        }
        catch (Exception exception)
        {
            AddGroupRows(rows, group, rule.TargetParameterName, AssignmentStatus.Failed, exception.Message);
            return;
        }

        rows.Add(first);
        if (first.Status is not (AssignmentStatus.Applied or AssignmentStatus.Converted))
        {
            for (var index = 1; index < group.Count; index++)
                rows.Add(CreateRow(group[index], rule.TargetParameterName, first.Status, first.Reason));
            return;
        }

        var reason = $"Записано в тип «{typeName}»";
        for (var index = 1; index < group.Count; index++)
            rows.Add(CreateRow(group[index], rule.TargetParameterName, AssignmentStatus.WrittenToType, reason));
    }

    private static void AddGroupRows(
        List<AssignmentResultRow> rows,
        List<Element> group,
        string parameterName,
        AssignmentStatus status,
        string? reason)
    {
        foreach (var element in group)
            rows.Add(CreateRow(element, parameterName, status, reason));
    }

    private static List<AssignmentResultRow> MarkRolledBack(List<AssignmentResultRow> rows)
    {
        var rolledBack = new List<AssignmentResultRow>(rows.Count);
        foreach (var row in rows)
        {
            rolledBack.Add(new AssignmentResultRow(
                row.ElementId,
                row.Category,
                row.ElementName,
                row.ParameterName,
                AssignmentStatus.Failed,
                "Транзакция откачена Revit"));
        }

        return rolledBack;
    }

    private static AssignmentResultRow CreateRow(
        Element element,
        string parameterName,
        AssignmentStatus status,
        string? reason = null)
    {
        return new AssignmentResultRow(
            element.Id.ToLong(),
            element.Category?.Name ?? string.Empty,
            element.Name,
            parameterName,
            status,
            reason);
    }

    private static void ReportProgress(Action<ProgressReport>? progress, string parameterName, int processed, int total) =>
        progress?.Invoke(new ProgressReport($"{parameterName} — {processed}/{total}", processed, total));
}
