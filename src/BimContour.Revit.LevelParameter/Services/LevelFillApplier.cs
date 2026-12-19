using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Core.Planning;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.Services;

/// <summary>
///     Applies the fill: resolves the included level assignments, walks the candidate elements,
///     determines each element's level (rooms by their association, everything else geometrically)
///     and writes the level value through <see cref="LevelParameterWriter" />.
/// </summary>
internal sealed class LevelFillApplier
{
    private readonly ILogger<LevelParameterEngine> _logger;
    private readonly LevelCatalogService _catalog;
    private readonly ElementLevelResolver _resolver;
    private readonly LevelParameterWriter _writer;

    public LevelFillApplier(
        ILogger<LevelParameterEngine> logger,
        LevelCatalogService catalog,
        ElementLevelResolver resolver,
        LevelParameterWriter writer)
    {
        _logger = logger;
        _catalog = catalog;
        _resolver = resolver;
        _writer = writer;
    }

    /// <summary>
    ///     Applies the settings: writes each included level's value into the target parameter on the
    ///     elements of that level and saves the settings into the document, all in one transaction.
    ///     An element is assigned to the level by the height band its geometry falls into (rooms —
    ///     by the level they are placed on); a level outside the fill hands the element to the nearest
    ///     configured level below it. Elements of excluded categories and elements below every
    ///     configured level are left untouched and reported only in the summary counters, without
    ///     result rows.
    /// </summary>
    public ApplySummary Apply(Document document, LevelParameterSettings settings, Action<ProgressReport>? progress = null)
    {
        var started = Stopwatch.StartNew();
        var totals = new FillCounters();
        var results = new List<ElementResult>();
        var notConfiguredIds = new List<long>();
        var missingParameterIds = new List<long>();
        var undeterminedIds = new List<long>();
        var fallbackBelowIds = new List<long>();

        var levels = _catalog.ListOrderedLevels(document);
        var bands = _catalog.ListLevelBands(document);
        var levelKeyById = levels.ToDictionary(level => level.Id, level => level.UniqueId);

        using var failures = new FailureCollector(document.Application);
        using var transaction = new Transaction(document, "LevelParameter: Fill level parameter");
        transaction.Start();

        var targets = BuildTargets(settings, document, totals);
        var configuredKeys = new HashSet<string>(targets.Select(target => target.Assignment.Key), StringComparer.Ordinal);

        _logger.LogInformation(
            "LevelParameter: заполнение начато — параметр «{ParameterName}», область: {Scope}, уровней в настройках: {LevelCount}.",
            settings.TargetParameterName, settings.Scope, targets.Count);

        // The candidate set is every instance of the model: the level is determined from geometry
        // (rooms — from their association), so the element's own level association must not restrict
        // the set — it may be unset on valid elements. The hash set is a safety net against
        // duplicates from a corrupt document.
        var candidates = _catalog.ResolveCandidates(document, settings.Scope).ToList();
        var total = candidates.Count;
        if (total > 0)
            progress?.Invoke(new ProgressReport("Подготовка…", 0, total));

        var excludedCategoryIds = new HashSet<long>(settings.ExcludedCategoryIds);
        var seen = new HashSet<ElementId>();
        var targetByElement = new Dictionary<long, LevelTarget>();
        var processed = 0;
        foreach (var element in candidates)
        {
            processed++;

            if (!seen.Add(element.Id))
            {
                ReportProgress(progress, processed, total);
                continue;
            }

            // Excluded categories and unmarked levels are out of scope, not errors: they are counted
            // in the summary and do not produce result rows.
            if (element.Category is not null && excludedCategoryIds.Contains(element.Category.Id.ToLong()))
            {
                totals.Excluded++;
                ReportProgress(progress, processed, total);
                continue;
            }

            var (result, target) = ApplyElement(
                element,
                settings.TargetParameterName,
                targets,
                configuredKeys,
                bands,
                levelKeyById,
                totals,
                notConfiguredIds,
                missingParameterIds,
                undeterminedIds,
                fallbackBelowIds);
            if (result is not null && target is not null)
            {
                results.Add(result);
                targetByElement[result.ElementId] = target;
            }

            ReportProgress(progress, processed, total);
        }

        if (missingParameterIds.Count > 0)
            _logger.LogInformation(
                "LevelParameter: у {Count} элементов нет параметра экземпляра «{ParameterName}» (первые id: {Ids}).",
                totals.MissingParameter, settings.TargetParameterName, string.Join(", ", missingParameterIds));

        if (undeterminedIds.Count > 0)
            _logger.LogInformation(
                "LevelParameter: у {Count} элементов не удалось определить уровень (первые id: {Ids}).",
                totals.UndeterminedLevel, string.Join(", ", undeterminedIds));

        if (notConfiguredIds.Count > 0)
            _logger.LogInformation(
                "LevelParameter: {Count} элементов оставлены без записи — их уровень не отмечен в настройках, а уровня ниже в настройках нет (первые id: {Ids}).",
                totals.NotConfigured, string.Join(", ", notConfiguredIds));

        if (fallbackBelowIds.Count > 0)
            _logger.LogInformation(
                "LevelParameter: {Count} элементов записаны значением уровня ниже — их собственный уровень не отмечен в настройках (первые id: {Ids}).",
                totals.FallbackBelow, string.Join(", ", fallbackBelowIds));

        if (totals.Excluded > 0)
            _logger.LogInformation(
                "LevelParameter: {Count} элементов пропущены — их категории исключены в настройках.",
                totals.Excluded);

        if (!new LevelSettingsStore(document).Save(settings))
            _logger.LogWarning("Level parameter settings were not saved into the document.");

        // The element loop is over: the commit is the last phase and Revit can surface a warning
        // dialog here — the bar must not sit at 100% pretending the run is done.
        progress?.Invoke(new ProgressReport("Фиксация изменений…", total, total));
        transaction.Commit();

        // Revit can resolve a failure with a rollback instead of throwing: no write persisted, so
        // every element row is reported as failed for that reason.
        if (transaction.GetStatus() != TransactionStatus.Committed)
        {
            _logger.LogWarning("LevelParameter: транзакция заполнения откачена Revit — результаты помечены ошибкой.");
            results = MarkRolledBack(results);
            foreach (var target in targets) target.Counters.MoveAppliedToFailed();
        }

        // Revit may reject writes only when the transaction commits; the failures raised there are
        // mapped onto the rows after the fact: an error → Failed + reason, a warning → reason only.
        results = LevelFailureMapper.Map(results, failures.Failures, targetByElement);

        var textsByTarget = LevelFailureMapper.TextsByTarget(failures.Failures, targetByElement);
        var loggedTexts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var target in targets)
        {
            var failureTexts = textsByTarget.TryGetValue(target, out var targetTexts)
                ? targetTexts
                : (IReadOnlyCollection<string>)Array.Empty<string>();
            foreach (var text in failureTexts) loggedTexts.Add(text);
            LevelFailureMapper.LogTarget(_logger, target, failureTexts);
            totals.Add(target.Counters);
        }

        var unmatchedTexts = failures.Failures
            .Select(failure => failure.DescriptionText)
            .Where(text => !loggedTexts.Contains(text))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (unmatchedTexts.Count > 0)
            _logger.LogInformation(
                "LevelParameter: предупреждения/ошибки Revit при заполнении: {Texts}.",
                string.Join("; ", unmatchedTexts));

        var documentSaved = SaveDocument(document);

        _logger.LogInformation(
            "LevelParameter: итого за {Elapsed} мс — записано: {Applied}, преобразовано: {Converted}, без изменений: {Unchanged}, без параметра: {MissingParameter}, только чтение: {ReadOnly}, ошибок: {Failed}, уровней не найдено: {MissingLevels}, по геометрии: {Moved}, по уровню ниже: {FallbackBelow}, не определён уровень: {UndeterminedLevel}, не настроено: {NotConfigured}, исключено: {Excluded}.",
            started.ElapsedMilliseconds, totals.Applied, totals.Converted, totals.Unchanged, totals.MissingParameter, totals.ReadOnly, totals.Failed, totals.MissingLevels, totals.Moved, totals.FallbackBelow, totals.UndeterminedLevel, totals.NotConfigured, totals.Excluded);

        return totals.ToSummary(results, documentSaved);
    }

    /// <summary>
    ///     The included assignments resolved against the document; missing levels are counted on the
    ///     totals and skipped.
    /// </summary>
    private IReadOnlyList<LevelTarget> BuildTargets(LevelParameterSettings settings, Document document, FillCounters totals)
    {
        var targets = new List<LevelTarget>();
        foreach (var assignment in settings.Assignments)
        {
            if (!assignment.IsIncluded || string.IsNullOrWhiteSpace(assignment.Value))
                continue;

            var level = document.GetElement(assignment.Key) as Level;
            if (level is null)
            {
                _logger.LogWarning("LevelParameter: уровень по ключу {Key} не найден.", assignment.Key);
                totals.MissingLevels++;
                continue;
            }

            targets.Add(new LevelTarget(assignment, level));
        }

        return targets;
    }

    /// <summary>
    ///     The settings live inside the document, so the document is persisted right away: a session
    ///     closed without saving would silently drop the fill and the settings together. Best effort —
    ///     a never-saved or centrally owned document still keeps the data until Revit's own save.
    /// </summary>
    private bool SaveDocument(Document document)
    {
        try
        {
            document.Save();
            return true;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "LevelParameter: не удалось сохранить документ автоматически — сохраните его вручную.");
            return false;
        }
    }

    /// <summary>
    ///     Writes the level value into one element and reports the outcome. The parameter is resolved
    ///     first, so geometry is only read for elements that can receive the value. The element then
    ///     receives the value of the level its geometry sits in (a room — of the level it is placed
    ///     on); when that level is not part of the fill, the nearest level below it that is part of the
    ///     fill supplies the value. Only elements below every configured level stay untouched and
    ///     produce no result row. The target is returned alongside the row, so commit-time failures
    ///     can be attributed to it.
    /// </summary>
    private (ElementResult? Result, LevelTarget? Target) ApplyElement(
        Element element,
        string targetParameterName,
        IReadOnlyList<LevelTarget> targets,
        ISet<string> configuredKeys,
        IReadOnlyList<LevelElevation> bands,
        IReadOnlyDictionary<ElementId, string> levelKeyById,
        FillCounters totals,
        List<long> notConfiguredIds,
        List<long> missingParameterIds,
        List<long> undeterminedIds,
        List<long> fallbackBelowIds)
    {
        var elementId = element.Id.ToLong();
        var parameter = element.FindParameter(targetParameterName);

        // FindParameter also resolves the element's type parameters. Writing into one would change
        // every instance of the type on all levels, so only instance parameters are filled; a name
        // that resolves to a type parameter counts as missing.
        if (parameter is null || parameter.Element is null || parameter.Element.Id != element.Id)
        {
            totals.MissingParameter++;
            if (missingParameterIds.Count < LevelFillResults.MaxLoggedIds) missingParameterIds.Add(elementId);
            return (LevelFillResults.CreateResult(
                element,
                ElementStatus.MissingParameter,
                string.Empty,
                $"Нет параметра экземпляра «{targetParameterName}»."), null);
        }

        var bandKey = _resolver.BandKeyOf(element, bands, levelKeyById);
        if (bandKey is null)
        {
            totals.UndeterminedLevel++;
            if (undeterminedIds.Count < LevelFillResults.MaxLoggedIds) undeterminedIds.Add(elementId);
            return (LevelFillResults.CreateResult(
                element,
                ElementStatus.UndeterminedLevel,
                string.Empty,
                "Геометрия элемента недоступна — уровень не определён."), null);
        }

        // A level without a value in the fill (a stair-landing or technical datum) does not leave the
        // element unwritten: the storey it sits in is the nearest configured level below its band.
        var configuredKey = LevelFallback.Resolve(bandKey, bands, configuredKeys);
        if (configuredKey is null)
        {
            totals.NotConfigured++;
            if (notConfiguredIds.Count < LevelFillResults.MaxLoggedIds) notConfiguredIds.Add(elementId);
            return (null, null);
        }

        var target = targets.First(candidate => candidate.Assignment.Key == configuredKey);
        var result = _writer.ApplyToTarget(parameter, element, target);

        if (!string.Equals(configuredKey, bandKey, StringComparison.Ordinal))
        {
            totals.FallbackBelow++;
            if (fallbackBelowIds.Count < LevelFillResults.MaxLoggedIds) fallbackBelowIds.Add(elementId);
            result = LevelFillResults.WithReason(
                result,
                $"Уровень элемента не отмечен в настройках — взято значение уровня ниже «{target.Level.Name}».");
        }

        // Counted as "moved" only when the value was actually applied from another level than the
        // one the model associates the element with. The association is diagnostic only — it never
        // decides the level the value is taken from, except for spatial elements (rooms), which are
        // assigned by their association and therefore never count as moved here.
        if (result.Status is ElementStatus.Applied or ElementStatus.Converted
            && levelKeyById.TryGetValue(element.LevelId, out var declaredKey)
            && declaredKey != bandKey)
            target.Counters.Moved++;

        return (result, target);
    }

    /// <summary>
    ///     Turns every element row into a failure after Revit rolled the fill commit back: nothing
    ///     persisted, so no row may keep its success status.
    /// </summary>
    private static List<ElementResult> MarkRolledBack(List<ElementResult> results)
    {
        var rolledBack = new List<ElementResult>(results.Count);
        foreach (var row in results)
            rolledBack.Add(new ElementResult(
                row.ElementId,
                row.Category,
                row.ElementName,
                ElementStatus.Failed,
                row.WrittenValue,
                "Транзакция откачена Revit"));

        return rolledBack;
    }

    /// <summary>
    ///     Reports the iteration counter, not the outcome: skipped elements advance the bar too, so it
    ///     always reaches the total. The progress service is non-blocking, so this is safe in the loop.
    /// </summary>
    private static void ReportProgress(Action<ProgressReport>? progress, int processed, int total) =>
        progress?.Invoke(new ProgressReport($"Элементы: {processed}/{total}", processed, total));
}
