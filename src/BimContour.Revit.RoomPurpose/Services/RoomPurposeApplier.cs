using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.RoomPurpose.Core.Definitions;
using BimContour.Revit.RoomPurpose.Core.Rules;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.RoomPurpose.Services;

/// <summary>
///     Applies the room type: the full fill resolves every included element by the ordered rules,
///     while the «Назначение» tab writes one chosen rule's value to the elements that rule matches
///     and leaves every other element untouched. Both run inside a single transaction, which also
///     saves the settings into the document.
/// </summary>
internal sealed class RoomPurposeApplier
{
    private readonly ILogger<RoomPurposeEngine> _logger;
    private readonly PurposeElementCatalogService _catalog;
    private readonly RoomPurposeWriter _writer = new();

    public RoomPurposeApplier(ILogger<RoomPurposeEngine> logger, PurposeElementCatalogService catalog)
    {
        _logger = logger;
        _catalog = catalog;
    }

    /// <summary>
    ///     Applies the settings to every element the filter includes, saves the settings and reports
    ///     the per-element outcomes, all in one transaction.
    /// </summary>
    public RoomFillSummary Apply(Document document, PurposeRuleSet settings, Action<ProgressReport>? progress = null)
    {
        var started = Stopwatch.StartNew();
        var counters = new FillCounters();
        var results = new List<ElementResult>();

        using var failures = new FailureCollector(document.Application);
        var linkedRooms = new LinkedRoomResolver(_logger, document);
        using var transaction = new Transaction(document, "RoomPurpose: Fill room type");
        transaction.Start();

        var elements = _catalog.ListElements(document);
        var included = IncludedElements(elements, settings, counters);

        var wallParameterNames = ParameterNamesOf(settings.Rules, RuleSource.WallHost);
        var roomParameterNames = ParameterNamesOf(settings.Rules, RuleSource.Rooms, RuleSource.RoomsPair, RuleSource.RoomsNamed);
        var readRooms = HasRoomRules(settings.Rules);

        _logger.LogInformation(
            "RoomPurpose: заполнение начато — параметр «{ParameterName}», отбор: {FilterMode} по «{FilterParameter}» = «{FilterValue}», элементов: {ElementCount} (люков: {HatchCount}), исключено фильтром: {ExcludedCount}.",
            settings.TargetParameterName, settings.DoorFilterMode, settings.DoorFilterParameterName, settings.DoorFilterValue,
            included.Count, included.Count(element => element.IsHatch), counters.Excluded);

        if (readRooms) LogLinkedRoomSources(linkedRooms);

        if (counters.Excluded > 0) ReportExclusionDiagnostics(elements, settings);

        var processed = 0;
        foreach (var element in included)
        {
            processed++;
            results.Add(ApplyElement(document, element, settings, wallParameterNames, roomParameterNames, readRooms, linkedRooms, counters));
            ReportProgress(progress, $"Элементы: {processed}/{included.Count}", processed, included.Count);
        }

        if (readRooms) LogLinkedRoomStats(linkedRooms);

        if (!new RoomSettingsStore(document).Save(settings))
            _logger.LogWarning("RoomPurpose: настройки не сохранены в документ.");

        // The element loop is over: the commit is the last phase and Revit can surface a warning
        // dialog here — the bar must not sit at 100% pretending the run is done.
        progress?.Invoke(new ProgressReport("Фиксация изменений…", included.Count, included.Count));
        transaction.Commit();

        RollBackOutcomes(transaction, ref results, counters);

        // Commit-time failures surface as Revit warnings/errors and are logged here; the rows they
        // belong to cannot be attributed reliably after the fact, so they keep their write status
        // unless Revit rolled the whole transaction back above.
        LogCommitFailures(failures, "заполнении");

        var documentSaved = SaveDocument(document);

        _logger.LogInformation(
            "RoomPurpose: итого за {Elapsed} мс — записано: {Applied}, без изменений: {Unchanged}, без параметра: {MissingParameter}, только чтение: {ReadOnly}, ошибок: {Failed}, исключено: {Excluded}.",
            started.ElapsedMilliseconds, counters.Applied, counters.Unchanged, counters.MissingParameter, counters.ReadOnly, counters.Failed, counters.Excluded);

        return counters.ToSummary(results, documentSaved);
    }

    /// <summary>
    ///     Applies one fill rule only: its value is written to the elements the filter includes and the
    ///     rule matches; every other element is left untouched and is only counted. Saves the settings
    ///     and the document in the same transaction.
    /// </summary>
    public RoomFillSummary AssignRule(
        Document document,
        PurposeRuleSet settings,
        PurposeRule rule,
        Action<ProgressReport>? progress = null)
    {
        var started = Stopwatch.StartNew();
        var counters = new FillCounters();
        var results = new List<ElementResult>();
        var unmatched = 0;

        using var failures = new FailureCollector(document.Application);
        var linkedRooms = new LinkedRoomResolver(_logger, document);
        using var transaction = new Transaction(document, "RoomPurpose: Assign room type");
        transaction.Start();

        var included = IncludedElements(_catalog.ListElements(document), settings, counters);

        // A refinement resolves the base result too, so the context is built from every fill rule plus
        // the selected one; the run still writes only the selected rule's value.
        var contextRules = settings.Rules.Concat(new[] { rule }).ToList();
        var wallParameterNames = ParameterNamesOf(contextRules, RuleSource.WallHost);
        var roomParameterNames = ParameterNamesOf(contextRules, RuleSource.Rooms, RuleSource.RoomsPair, RuleSource.RoomsNamed);
        var readRooms = HasRoomRules(contextRules);

        _logger.LogInformation(
            "RoomPurpose: назначение по одному условию начато — параметр «{ParameterName}», источник «{Source}», значение «{Value}», элементов: {ElementCount}, исключено фильтром: {ExcludedCount}.",
            settings.TargetParameterName, SourceLabel(rule.Source), rule.ResultValue, included.Count, counters.Excluded);

        if (readRooms) LogLinkedRoomSources(linkedRooms);

        var processed = 0;
        foreach (var element in included)
        {
            processed++;
            var context = CreateContext(document, element, settings, wallParameterNames, roomParameterNames, readRooms, linkedRooms);

            // A refinement applies only when the base result is one it refines, so the assignment
            // never writes the vitrage value to a МОП door.
            var resolution = PurposeResolver.ResolveSingle(settings, rule, context);
            if (resolution is null)
                unmatched++;
            else
                results.Add(WriteResolved(element, settings, resolution, counters));

            ReportProgress(progress, $"Элементы: {processed}/{included.Count}", processed, included.Count);
        }

        if (readRooms) LogLinkedRoomStats(linkedRooms);

        if (!new RoomSettingsStore(document).Save(settings))
            _logger.LogWarning("RoomPurpose: настройки не сохранены в документ.");

        progress?.Invoke(new ProgressReport("Фиксация изменений…", included.Count, included.Count));
        transaction.Commit();

        RollBackOutcomes(transaction, ref results, counters);
        LogCommitFailures(failures, "назначении");

        var documentSaved = SaveDocument(document);

        _logger.LogInformation(
            "RoomPurpose: назначение по одному условию за {Elapsed} мс — записано: {Applied}, без изменений: {Unchanged}, без параметра: {MissingParameter}, только чтение: {ReadOnly}, ошибок: {Failed}, не подошли под условие: {Unmatched}, исключено: {Excluded}.",
            started.ElapsedMilliseconds, counters.Applied, counters.Unchanged, counters.MissingParameter, counters.ReadOnly, counters.Failed, unmatched, counters.Excluded);

        return counters.ToSummary(results, documentSaved, unmatched);
    }

    /// <summary>
    ///     The elements the run processes, ordered by id; the door filter selects doors, a hatch
    ///     always takes part in the run.
    /// </summary>
    private List<PurposeElement> IncludedElements(
        IReadOnlyList<PurposeElement> elements,
        PurposeRuleSet settings,
        FillCounters counters)
    {
        var included = elements
            .Where(element => PassesFilter(element, settings))
            .OrderBy(element => element.Instance.Id.ToLong())
            .ToList();
        counters.Excluded = elements.Count - included.Count;
        return included;
    }

    /// <summary>
    ///     Resolves one element's fill value and writes it; every outcome counts and produces a row.
    /// </summary>
    private ElementResult ApplyElement(
        Document document,
        PurposeElement element,
        PurposeRuleSet settings,
        IReadOnlyList<string> wallParameterNames,
        IReadOnlyList<string> roomParameterNames,
        bool readRooms,
        LinkedRoomResolver linkedRooms,
        FillCounters counters)
    {
        var context = CreateContext(document, element, settings, wallParameterNames, roomParameterNames, readRooms, linkedRooms);
        var resolution = PurposeResolver.Resolve(settings, context);
        return WriteResolved(element, settings, resolution, counters);
    }

    private PurposeContext CreateContext(
        Document document,
        PurposeElement element,
        PurposeRuleSet settings,
        IReadOnlyList<string> wallParameterNames,
        IReadOnlyList<string> roomParameterNames,
        bool readRooms,
        LinkedRoomResolver linkedRooms)
    {
        var instance = element.Instance;
        return new PurposeContext(
            _catalog.WallTypeParameterValues(document, instance, wallParameterNames),
            _catalog.ReadRooms(instance, roomParameterNames, settings.RoomNameParameterName, readRooms, linkedRooms),
            element.FamilyName,
            element.TypeName,
            element.IsHatch);
    }

    /// <summary>
    ///     Writes a resolved value into the element's target parameter; a type-level parameter counts
    ///     as missing, so the write never changes every instance of the type.
    /// </summary>
    private ElementResult WriteResolved(
        PurposeElement element,
        PurposeRuleSet settings,
        PurposeResolution resolution,
        FillCounters counters)
    {
        var instance = element.Instance;
        var source = SourceLabel(resolution.MatchedSource, resolution.UsedLinkedRooms);

        var parameter = instance.FindParameter(settings.TargetParameterName);

        // FindParameter also resolves the element type's parameters. Writing into one would change
        // every instance of the type, so only instance parameters are filled; a name that resolves
        // to a type parameter counts as missing.
        if (parameter is null || parameter.Element is null || parameter.Element.Id != instance.Id)
        {
            counters.MissingParameter++;
            return RoomFillResults.CreateResult(
                instance,
                ElementStatus.MissingParameter,
                string.Empty,
                source,
                $"Нет параметра экземпляра «{settings.TargetParameterName}».");
        }

        var result = _writer.ApplyToTarget(parameter, instance, resolution.Value, source);
        CountOutcome(counters, result.Status);
        return result;
    }

    private bool PassesFilter(PurposeElement element, PurposeRuleSet settings)
    {
        // The door filter selects doors by the configured code parameter; a hatch always takes part in
        // the fill.
        if (element.IsHatch) return true;
        if (settings.DoorFilterMode == DoorFilterMode.All) return true;

        var value = _catalog.DoorFilterParameterValue(element.Instance, settings.DoorFilterParameterName);
        return DoorFilter.Passes(value, settings.DoorFilterMode, settings.DoorFilterValue);
    }

    /// <summary>
    ///     Diagnostics for an all-excluded run: the configured code parameter does not exist on the
    ///     doors or is empty there — the samples tell which level (instance/type) has it.
    /// </summary>
    private void ReportExclusionDiagnostics(IReadOnlyList<PurposeElement> elements, PurposeRuleSet settings)
    {
        foreach (var element in elements.Where(candidate => !candidate.IsHatch && !PassesFilter(candidate, settings)).Take(3))
        {
            var door = element.Instance;
            var values = _catalog.DoorFilterParameterValues(door, settings.DoorFilterParameterName);
            _logger.LogInformation(
                "RoomPurpose: пример исключённой двери «{Name}» (тип «{Type}»): «{Parameter}» на экземпляре = {Instance}, на типе = {TypeValue}.",
                door.Name, PurposeElementCatalogService.ResolveElementType(door)?.Name ?? "?", settings.DoorFilterParameterName,
                values.Instance is null ? "<нет>" : $"«{values.Instance}»",
                values.Type is null ? "<нет>" : $"«{values.Type}»");
        }

        var codeLikeParameters = elements
            .Where(element => !element.IsHatch)
            .Take(100)
            .SelectMany(element => PurposeElementCatalogService.ResolveElementType(element.Instance)?.Parameters.Cast<Parameter>() ?? Enumerable.Empty<Parameter>())
            .Select(parameter => parameter.Definition.Name)
            .Where(name => name.IndexOf("Код", StringComparison.OrdinalIgnoreCase) >= 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        _logger.LogInformation("RoomPurpose: параметры типов дверей, содержащие «Код»: {Names}.", string.Join(" | ", codeLikeParameters));
    }

    /// <summary>
    ///     The distinct parameter names the usable rules of the given sources reference; a name-based room
    ///     rule without a value reads no parameter and contributes none.
    /// </summary>
    private static IReadOnlyList<string> ParameterNamesOf(IReadOnlyList<PurposeRule> rules, params RuleSource[] sources) =>
        rules
            .Where(rule => rule is not null && rule.IsUsable && sources.Contains(rule.Source))
            .Select(rule => rule.ParameterName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>
    ///     Whether any usable rule reads rooms: without such a rule the rooms are not collected at all.
    /// </summary>
    private static bool HasRoomRules(IReadOnlyList<PurposeRule> rules) =>
        rules.Any(rule => rule is not null
                          && rule.IsUsable
                          && (rule.Source == RuleSource.Rooms
                              || rule.Source == RuleSource.RoomsPair
                              || rule.Source == RuleSource.RoomsNamed));

    /// <summary>The room sources of the run, so the journal shows where the values came from.</summary>
    private void LogLinkedRoomSources(LinkedRoomResolver linkedRooms)
    {
        if (!linkedRooms.HasSources)
        {
            _logger.LogInformation("RoomPurpose: загруженных связей с помещениями нет — помещения читаются только из своего документа.");
            return;
        }

        _logger.LogInformation(
            "RoomPurpose: помещения читаются из своего документа и из связей: {Sources}.",
            string.Join(", ", linkedRooms.SourceNames));
    }

    /// <summary>The linked-room counts of the run: which links actually contributed rooms.</summary>
    private void LogLinkedRoomStats(LinkedRoomResolver linkedRooms)
    {
        if (!linkedRooms.HasSources) return;

        _logger.LogInformation(
            "RoomPurpose: помещения из связей — элементов: {ElementCount}, помещений: {RoomCount}, направление двери не определено у {ProbeFailureCount}.",
            linkedRooms.ElementsWithLinkedRooms,
            linkedRooms.RoomCount,
            linkedRooms.ProbeFailureCount);
    }

    /// <summary>
    ///     The source label of the results table: the rule source, and «(связь)» on a room rule whose
    ///     value was decided by a room of a loaded linked model — the user sees where the value came from.
    /// </summary>
    private static string SourceLabel(RuleSource? source, bool usedLinkedRooms = false)
    {
        var label = source switch
        {
            RuleSource.Hatch => "Люк",
            RuleSource.ElementName => "Имя элемента",
            RuleSource.WallHost => "Стена-основа",
            RuleSource.Rooms => "Помещения",
            RuleSource.RoomsPair => "Помещения (разные)",
            RuleSource.RoomsNamed => "Помещения (имя)",
            _ => "По умолчанию"
        };

        return usedLinkedRooms ? label + " (связь)" : label;
    }

    private static void CountOutcome(FillCounters counters, ElementStatus status)
    {
        switch (status)
        {
            case ElementStatus.Applied:
                counters.Applied++;
                break;
            case ElementStatus.Unchanged:
                counters.Unchanged++;
                break;
            case ElementStatus.ReadOnly:
                counters.ReadOnly++;
                break;
            default:
                counters.Failed++;
                break;
        }
    }

    /// <summary>
    ///     Revit can resolve a failure with a rollback instead of throwing: no write persisted, so
    ///     every element row is reported as failed and the summary must not report successes that
    ///     never persisted.
    /// </summary>
    private void RollBackOutcomes(Transaction transaction, ref List<ElementResult> results, FillCounters counters)
    {
        if (transaction.GetStatus() == TransactionStatus.Committed) return;

        _logger.LogWarning("RoomPurpose: транзакция откачена Revit — результаты помечены ошибкой.");
        results = MarkRolledBack(results);
        counters.Failed += counters.Applied + counters.Unchanged + counters.MissingParameter + counters.ReadOnly;
        counters.Applied = 0;
        counters.Unchanged = 0;
        counters.MissingParameter = 0;
        counters.ReadOnly = 0;
    }

    private void LogCommitFailures(FailureCollector failures, string operation)
    {
        foreach (var text in FailureCollector.Describe(failures.Failures))
            _logger.LogInformation("RoomPurpose: предупреждение/ошибка Revit при {Operation}: {Text}.", operation, text);
    }

    /// <summary>
    ///     Turns every element row into a failure after Revit rolled the commit back: nothing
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
                row.FloorNumber,
                row.Source,
                "Транзакция откачена Revit"));

        return rolledBack;
    }

    /// <summary>
    ///     The settings live inside the document, so the document is persisted right away: a session
    ///     closed without saving would silently drop the fill and the settings together. Best effort.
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
            _logger.LogWarning(exception, "RoomPurpose: не удалось сохранить документ автоматически — сохраните его вручную.");
            return false;
        }
    }

    /// <summary>
    ///     Reports the iteration counter; the progress service is non-blocking, so this is safe in
    ///     the loop.
    /// </summary>
    private static void ReportProgress(Action<ProgressReport>? progress, string message, int processed, int total) =>
        progress?.Invoke(new ProgressReport(message, processed, total));

    /// <summary>Per-run counters; the excluded and unmatched counts are filled outside the write.</summary>
    private sealed class FillCounters
    {
        public int Applied { get; set; }

        public int Unchanged { get; set; }

        public int MissingParameter { get; set; }

        public int ReadOnly { get; set; }

        public int Failed { get; set; }

        public int Excluded { get; set; }

        public RoomFillSummary ToSummary(List<ElementResult> results, bool documentSaved, int unmatched = 0) => new(
            Applied,
            Unchanged,
            MissingParameter,
            ReadOnly,
            Failed,
            Excluded,
            documentSaved,
            results,
            unmatched);
    }
}
