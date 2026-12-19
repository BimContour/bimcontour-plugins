using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.SectionParameter.Core.Planning;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SectionParameter.Services;

/// <summary>
///     Applies the fill: resolves the included form assignments, finds the elements inside each
///     form's solids and writes the form name into the target parameter — all inside a single
///     transaction. An element inside several forms gets the name of the lower form.
/// </summary>
internal sealed class SectionFillApplier
{
    private readonly ILogger<SectionParameterEngine> _logger;
    private readonly FormCatalogService _catalog;
    private readonly SectionParameterWriter _writer;

    public SectionFillApplier(ILogger<SectionParameterEngine> logger, FormCatalogService catalog)
    {
        _logger = logger;
        _catalog = catalog;
        _writer = new SectionParameterWriter();
    }

    /// <summary>
    ///     Applies the settings: claims every candidate element by the forms whose solids contain it,
    ///     writes the name of the claiming form — the lower one when several forms claim the element —
    ///     and saves the settings, all in one transaction.
    /// </summary>
    public SectionFillSummary Apply(Document document, SectionParameterSettings settings, Action<ProgressReport>? progress = null)
    {
        var started = Stopwatch.StartNew();
        var totals = new FillCounters();
        var results = new List<ElementResult>();

        using var failures = new FailureCollector(document.Application);
        using var transaction = new Transaction(document, "SectionParameter: Fill sections");
        transaction.Start();

        var targets = BuildTargets(settings, document, totals);
        var candidates = _catalog.ResolveCandidates(document);
        totals.Excluded = _catalog.CountNoiseElements(document);
        var candidateIds = new HashSet<ElementId>(candidates.Select(element => element.Id));

        _logger.LogInformation(
            "SectionParameter: заполнение начато — параметр «{ParameterName}», форм: {FormCount}, кандидатов: {CandidateCount}.",
            settings.TargetParameterName, targets.Count, candidates.Count);

        // Phase 1: claim every candidate by the forms whose solids contain it.
        var claims = ClaimElements(document, targets, candidateIds, progress);

        // Phase 2: write the selected form name per element; a multiple-form element gets the name
        // of the lower form, and its row carries the choice in the reason. The write counters live
        // on the form targets, so a rolled-back transaction can move them into «Failed» per form.
        var claimTotal = claims.Count;
        var processed = 0;
        foreach (var (elementId, claimingForms) in claims.OrderBy(pair => pair.Key.ToLong()))
        {
            processed++;
            var element = document.GetElement(elementId);
            if (element is null)
            {
                ReportProgress(progress, $"Записи: {processed}/{claimTotal}", processed, claimTotal);
                continue;
            }

            FormTarget selectedForm;
            var note = string.Empty;
            if (claimingForms.Count > 1)
            {
                selectedForm = SelectLowerForm(claimingForms);
                note = DescribeMultipleForms(claimingForms, selectedForm);
                totals.MultipleFormsResolved++;
            }
            else
            {
                selectedForm = claimingForms[0];
            }

            results.Add(ApplyElement(element, settings.TargetParameterName, selectedForm, note));
            ReportProgress(progress, $"Записи: {processed}/{claimTotal}", processed, claimTotal);
        }

        totals.NotInAnyForm = candidates.Count - claims.Count;

        if (!new SectionSettingsStore(document).Save(settings))
            _logger.LogWarning("SectionParameter: настройки не сохранены в документ.");

        // The element loop is over: the commit is the last phase and Revit can surface a warning
        // dialog here — the bar must not sit at 100% pretending the run is done.
        progress?.Invoke(new ProgressReport("Фиксация изменений…", claimTotal, claimTotal));
        transaction.Commit();

        // Revit can resolve a failure with a rollback instead of throwing: no write persisted, so
        // every element row is reported as failed for that reason, and every per-form write counter
        // moves into «Failed» — the summary must not report successes that never persisted.
        if (transaction.GetStatus() != TransactionStatus.Committed)
        {
            _logger.LogWarning("SectionParameter: транзакция заполнения откачена Revit — результаты помечены ошибкой.");
            results = MarkRolledBack(results);
            foreach (var target in targets) target.Counters.MoveAppliedToFailed();
        }

        // Commit-time failures surface as Revit warnings/errors and are logged here; the rows they
        // belong to cannot be attributed reliably after the fact, so they keep their write status
        // unless Revit rolled the whole transaction back above.
        var failureTexts = FailureCollector.Describe(failures.Failures);
        foreach (var text in failureTexts)
            _logger.LogInformation("SectionParameter: предупреждение/ошибка Revit при заполнении: {Text}.", text);

        foreach (var target in targets) totals.Add(target.Counters);

        var documentSaved = SaveDocument(document);

        _logger.LogInformation(
            "SectionParameter: итого за {Elapsed} мс — записано: {Applied}, преобразовано: {Converted}, без изменений: {Unchanged}, в нескольких формах (выбрана нижняя): {MultipleFormsResolved}, без параметра: {MissingParameter}, только чтение: {ReadOnly}, ошибок: {Failed}, не в форме: {NotInAnyForm}, исключено: {Excluded}, форм не найдено: {MissingForm}.",
            started.ElapsedMilliseconds, totals.Applied, totals.Converted, totals.Unchanged, totals.MultipleFormsResolved, totals.MissingParameter, totals.ReadOnly, totals.Failed, totals.NotInAnyForm, totals.Excluded, totals.MissingForm);

        return totals.ToSummary(results, documentSaved);
    }

    /// <summary>
    ///     The included assignments resolved against the document; missing form elements are counted
    ///     and skipped. The written value is the form's current name read from the document.
    /// </summary>
    private IReadOnlyList<FormTarget> BuildTargets(SectionParameterSettings settings, Document document, FillCounters totals)
    {
        var targets = new List<FormTarget>();
        foreach (var assignment in settings.FormAssignments)
        {
            if (!assignment.IsIncluded) continue;

            var form = _catalog.ResolveFormInstance(document, assignment.Key);
            if (form is null)
            {
                _logger.LogWarning("SectionParameter: форма по ключу {Key} не найдена.", assignment.Key);
                totals.MissingForm++;
                continue;
            }

            targets.Add(new FormTarget(_catalog.GetFormName(form), SolidsOf(form)));
        }

        return targets;
    }

    /// <summary>
    ///     Claims every candidate element by the forms whose solids contain it: the claims map holds
    ///     the claiming form targets per element id, in the form table's order. A form claims an
    ///     element once, even when several of its solids intersect it. Same-named forms collapse into
    ///     one claim: the name is the written value, so the choice between them cannot change the
    ///     result.
    /// </summary>
    private Dictionary<ElementId, List<FormTarget>> ClaimElements(
        Document document,
        IReadOnlyList<FormTarget> targets,
        HashSet<ElementId> candidateIds,
        Action<ProgressReport>? progress)
    {
        var claims = new Dictionary<ElementId, List<FormTarget>>();
        var processed = 0;
        foreach (var target in targets)
        {
            processed++;
            ReportProgress(progress, $"Формы: {processed}/{targets.Count}", processed, targets.Count);

            foreach (var solid in target.Solids)
            {
                foreach (var element in document.CollectElements()
                             .WherePasses(new ElementIntersectsSolidFilter(solid))
                             .Instances()
                             .ToElements())
                {
                    if (!candidateIds.Contains(element.Id)) continue;

                    if (!claims.TryGetValue(element.Id, out var claimingForms))
                    {
                        claimingForms = new List<FormTarget>();
                        claims[element.Id] = claimingForms;
                    }

                    if (ContainsFormNamed(claimingForms, target.Name)) continue;
                    claimingForms.Add(target);
                }
            }
        }

        return claims;
    }

    /// <summary>
    ///     Whether the claim list already holds a form with this name; the allocation-free check for
    ///     the element loop.
    /// </summary>
    private static bool ContainsFormNamed(IReadOnlyList<FormTarget> claimingForms, string name)
    {
        for (var index = 0; index < claimingForms.Count; index++)
        {
            if (string.Equals(claimingForms[index].Name, name, StringComparison.Ordinal)) return true;
        }

        return false;
    }

    /// <summary>
    ///     The lower of the claiming forms: the form whose geometry starts at the lowest elevation.
    ///     Equal elevations keep the first claim, so the choice follows the form table's order.
    /// </summary>
    private static FormTarget SelectLowerForm(IReadOnlyList<FormTarget> claimingForms)
    {
        var candidates = new FormCandidate[claimingForms.Count];
        for (var index = 0; index < claimingForms.Count; index++)
            candidates[index] = claimingForms[index].Candidate;

        return claimingForms[LowerFormSelector.SelectLowest(candidates)];
    }

    /// <summary>
    ///     The multiple-form note of a result row: the claiming form names and the chosen form. A tie
    ///     on the lowest elevation names the table order as the rule behind the choice.
    /// </summary>
    private static string DescribeMultipleForms(IReadOnlyList<FormTarget> claimingForms, FormTarget selectedForm)
    {
        var names = string.Join(", ", claimingForms.Select(form => "«" + form.Name + "»"));
        var hasTie = claimingForms.Any(form =>
            !ReferenceEquals(form, selectedForm) && form.LowestElevation == selectedForm.LowestElevation);

        return hasTie
            ? $"В нескольких формах: {names} — выбрана первая из форм с наименьшей отметкой «{selectedForm.Name}»."
            : $"В нескольких формах: {names} — выбрана нижняя «{selectedForm.Name}».";
    }

    /// <summary>
    ///     Writes the selected form's name into one element and reports the outcome. The parameter is
    ///     resolved first, so geometry-free candidates still produce their row. The write outcomes
    ///     count on the form's own counters, so a rollback can move them into «Failed» per form.
    /// </summary>
    private ElementResult ApplyElement(Element element, string targetParameterName, FormTarget target, string note)
    {
        var parameter = element.FindParameter(targetParameterName);

        // FindParameter also resolves the element's type parameters. Writing into one would change
        // every instance of the type, so only instance parameters are filled; a name that resolves
        // to a type parameter counts as missing.
        if (parameter is null || parameter.Element is null || parameter.Element.Id != element.Id)
        {
            target.Counters.MissingParameter++;
            return SectionFillResults.CreateResult(
                element,
                ElementStatus.MissingParameter,
                string.Empty,
                SectionFillResults.ComposeReason(note, $"Нет параметра экземпляра «{targetParameterName}»."));
        }

        var result = _writer.ApplyToTarget(parameter, element, target.Name, note);
        CountOutcome(target.Counters, result.Status);
        return result;
    }

    private static void CountOutcome(FillCounters counters, ElementStatus status)
    {
        switch (status)
        {
            case ElementStatus.Applied:
                counters.Applied++;
                break;
            case ElementStatus.Converted:
                counters.Converted++;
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
    ///     The form's solids: the geometry unpacked from nested <see cref="GeometryInstance" />
    ///     objects down to solids with faces. A form without readable solids claims nothing.
    /// </summary>
    private static IReadOnlyList<Solid> SolidsOf(Element form)
    {
        var options = new Options
        {
            ComputeReferences = false,
            IncludeNonVisibleObjects = false
        };

        var geometry = form.get_Geometry(options);
        var solids = new List<Solid>();
        if (geometry is null) return solids;

        var stack = new Stack<GeometryObject>();
        stack.Push(geometry);
        while (stack.Count > 0)
        {
            switch (stack.Pop())
            {
                case Solid solid:
                    if (solid.Faces.Size > 0 && Math.Abs(solid.Volume) > 1e-9) solids.Add(solid);
                    break;

                case GeometryInstance instance:
                    var instanceGeometry = instance.GetInstanceGeometry();
                    if (instanceGeometry is not null) stack.Push(instanceGeometry);
                    break;

                case GeometryElement geometryElement:
                    foreach (var geometryObject in geometryElement) stack.Push(geometryObject);
                    break;
            }
        }

        return solids;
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
            _logger.LogWarning(exception, "SectionParameter: не удалось сохранить документ автоматически — сохраните его вручную.");
            return false;
        }
    }

    /// <summary>
    ///     Reports the iteration counter; the progress service is non-blocking, so this is safe in
    ///     the loop.
    /// </summary>
    private static void ReportProgress(Action<ProgressReport>? progress, string message, int processed, int total) =>
        progress?.Invoke(new ProgressReport(message, processed, total));
}
