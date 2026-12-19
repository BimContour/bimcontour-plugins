using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Models;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.Services;

/// <summary>
///     Creates the level views of the «Планы» and «3D» tabs: one floor plan created on the level, or
///     one isometric 3D view, per included level. Each view receives the view template the user chose
///     and an isolation filter on the level parameter — the same inverted rule as the check views, so
///     only the level's elements stay visible. A view template may control the view filters (the
///     default): such a view ignores a filter added to it, so the view then gets its own copy of the
///     template carrying the filter. The user's template itself is never modified. The template is
///     optional: without one the view is created like a check view, with the isolation filter only.
///     The filter itself is optional on the «Планы» tab: switched off, the view receives only its
///     template and no copy is made, because the copy exists solely to carry the filter. A level view
///     left without a filter by an earlier run (the parameter used to be unsupported) receives the
///     filter on the next run — the existing view keeps its camera and placement.
/// </summary>
public sealed partial class LevelViewService
{
    private const string EmptyParameterReason = "Параметр этажа не указан на вкладке «Настройка» — вид создан без фильтра.";

    private readonly CheckViewService _checkViews;
    private readonly ILogger<LevelViewService> _logger;

    public LevelViewService(CheckViewService checkViews, ILogger<LevelViewService> logger)
    {
        _checkViews = checkViews;
        _logger = logger;
    }

    /// <summary>
    ///     The document's view templates of the tab's kind, ordered by name, for the template combo.
    /// </summary>
    public IReadOnlyList<ViewTemplateOption> ListTemplates(Document document, LevelViewKind kind)
    {
        var viewType = kind == LevelViewKind.FloorPlan ? ViewType.FloorPlan : ViewType.ThreeD;
        return document.CollectElements()
            .OfClass<View>()
            .ToElements()
            .Cast<View>()
            .Where(view => view.IsTemplate && view.ViewType == viewType)
            .OrderBy(view => view.Name, StringComparer.OrdinalIgnoreCase)
            .Select(view => new ViewTemplateOption(view.Id.ToLong(), view.Name))
            .ToList();
    }

    /// <summary>
    ///     The names of every view in the document, compared case-insensitively.
    /// </summary>
    public HashSet<string> ListExistingViewNames(Document document) => _checkViews.ListExistingViewNames(document);

    /// <summary>
    ///     Creates the rows' level views in one transaction. A view whose name already exists is
    ///     reported as already existing and not recreated — unless it carries no filter, which means
    ///     an earlier run could not build one: such a view receives the filter then. A row's failure
    ///     does not abort the batch. A null template option (or the «Без шаблона» entry) means no
    ///     template: the view is created like a check view, with the isolation filter only. The
    ///     option's name is the fallback key when the id cannot be resolved (see
    ///     <see cref="ResolveTemplate" />). When <paramref name="applyFilter" /> is false the parameter
    ///     is not resolved at all and the view receives only its template.
    /// </summary>
    public IReadOnlyList<CheckViewOutcome> CreateViews(
        Document document,
        ViewTemplateOption? templateOption,
        LevelViewKind kind,
        string parameterName,
        IReadOnlyList<LevelViewPlanRow> rows,
        Action<ProgressReport>? progress = null,
        bool applyFilter = true)
    {
        var started = Stopwatch.StartNew();
        _logger.LogInformation(
            "LevelParameter: создание видов уровня начато — вид: {Kind}, шаблон: {Template}, фильтр: {ApplyFilter}, видов: {Count}.",
            kind,
            templateOption is null || templateOption.Id is null ? "нет" : $"«{templateOption.Name}» ({templateOption.Id})",
            applyFilter,
            rows.Count);

        View? template = null;
        if (templateOption is { Id: not null } chosen)
        {
            if (ResolveTemplate(document, kind, chosen) is not { } resolved)
            {
                _logger.LogWarning(
                    "LevelParameter: шаблон вида «{TemplateName}» ({TemplateId}) не найден — виды не созданы.",
                    chosen.Name,
                    chosen.Id);
                return FailAll(rows, $"Шаблон вида «{chosen.Name}» не найден.");
            }

            template = resolved;
        }

        var context = CreateContext(document, kind, template, parameterName, applyFilter);
        using var transaction = new Transaction(document, "LevelParameter: Create level views");
        transaction.Start();
        var outcomes = CreateAllRows(context, rows, progress);

        // The creation loop is over: the commit is the last phase and Revit can surface a warning
        // dialog here — the bar must not sit at 100% pretending the run is done.
        progress?.Invoke(new ProgressReport("Фиксация изменений…", rows.Count, rows.Count));
        transaction.Commit();

        // Revit can reject the batch at commit time; nothing then actually exists in the document.
        if (transaction.GetStatus() != TransactionStatus.Committed)
        {
            _logger.LogWarning("LevelParameter: транзакция создания видов откачена Revit — все строки помечены ошибкой.");
            outcomes = FailAll(rows, "Транзакция откачена Revit.");
        }

        LogSummary(started, outcomes);
        return outcomes;
    }

    /// <summary>
    ///     Activates the rows' views one by one; the last activated view stays current. Rows whose
    ///     view does not exist are reported as missing.
    /// </summary>
    public IReadOnlyList<CheckViewOutcome> OpenViews(
        UIDocument uiDocument,
        LevelViewKind kind,
        IReadOnlyList<LevelViewPlanRow> rows,
        Action<ProgressReport>? progress = null)
    {
        var started = Stopwatch.StartNew();
        _logger.LogInformation("LevelParameter: открытие видов уровня начато — вид: {Kind}, видов: {Count}.", kind, rows.Count);

        var outcomes = _checkViews.OpenViews(uiDocument, rows, progress);

        _logger.LogInformation(
            "LevelParameter: открытие видов уровня завершено за {Elapsed} мс — открыто: {Opened}, отсутствуют: {Missing}, ошибок: {Failed}.",
            started.ElapsedMilliseconds,
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Opened),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Missing),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Failed));

        return outcomes;
    }

    /// <summary>
    ///     Resolves the chosen template in the document, by id first and by name as the fallback. The
    ///     name is needed because on Revit 2022/2023 the API hands element ids over as int32: a
    ///     template with an id above int32.MaxValue reads as a negative long there, and negative ids
    ///     cannot be turned back into an ElementId — GetElement throws on them. Same-named templates
    ///     are resolved to the first match; the combo lists the templates of the tab's kind, so the
    ///     lookup is scoped to that kind.
    /// </summary>
    private static View? ResolveTemplate(Document document, LevelViewKind kind, ViewTemplateOption option)
    {
        if (option.Id is { } id && id > 0)
        {
            try
            {
                if (id.ToElementId().ToElement<View>(document) is { IsTemplate: true } template)
                    return template;
            }
            catch (InvalidOperationException)
            {
                // ToElement throws when GetElement returns null for an id that points at no
                // element; the name fallback below resolves what the id could not.
            }
        }

        var viewType = kind == LevelViewKind.FloorPlan ? ViewType.FloorPlan : ViewType.ThreeD;
        return document.CollectElements()
            .OfClass<View>()
            .ToElements()
            .Cast<View>()
            .FirstOrDefault(view => view.IsTemplate
                && view.ViewType == viewType
                && string.Equals(view.Name, option.Name, StringComparison.OrdinalIgnoreCase));
    }

    private static List<CheckViewOutcome> FailAll(IReadOnlyList<LevelViewPlanRow> rows, string message) =>
        rows.Select(row => new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Failed, message)).ToList();

    private void LogSummary(Stopwatch started, IReadOnlyList<CheckViewOutcome> outcomes)
    {
        _logger.LogInformation(
            "LevelParameter: создание видов уровня завершено за {Elapsed} мс — создано: {Created}, без фильтра: {WithoutFilter}, уже существуют: {AlreadyExists}, ошибок: {Failed}.",
            started.ElapsedMilliseconds,
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Created),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.CreatedWithoutFilter),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.AlreadyExists),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Failed));
    }
}
