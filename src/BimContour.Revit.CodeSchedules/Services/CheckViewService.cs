using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.CodeSchedules.Core.CheckViews;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     Creates and opens the check views: one 3D view per classifier code — or, for a row with a
///     value filter, one per paired parameter value of the code — filtered to the elements whose code
///     parameter equals the code and, when the row carries a value filter, whose value parameter
///     equals the value. Every view is created together with its filters and a view template carrying
///     them, so the view is template-driven and the code's filters can be reused for other views.
///     The filters are built per position category (<see cref="CheckViewFilterBuilder" />): each
///     filter covers a single category, which keeps a type parameter filterable, so a multi-category
///     position gets one filter per category and a type parameter works as the code parameter. A
///     plain code filter hides every element whose code differs from the position's code; a value
///     filter hides every element whose code and value do not match both. Categories outside the
///     position are hidden as well. A position whose category falls back (see
///     <see cref="CategoryResolver" />) filters its fallback categories the same way.
/// </summary>
public sealed partial class CheckViewService
{
    private readonly CategoryResolver _categories;
    private readonly ILogger<CheckViewService> _logger;

    public CheckViewService(CategoryResolver categories, ILogger<CheckViewService> logger)
    {
        _categories = categories;
        _logger = logger;
    }

    /// <summary>
    ///     The names of the document's regular 3D views, compared case-insensitively. Check views
    ///     share their names with the code's schedules, and a schedule named like a check view must
    ///     not make its row read as «already exists», so only 3D views count.
    /// </summary>
    public HashSet<string> ListExistingViewNames(Document document)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in document.CollectElements().OfClass<View3D>().ToElements().Cast<View3D>())
        {
            if (view.IsTemplate) continue;
            names.Add(view.Name);
        }

        return names;
    }

    /// <summary>
    ///     Creates the rows' check views in one transaction. A view whose name already exists is
    ///     reported as already existing and not recreated — unless it carries no filter at all: such
    ///     a view is a leftover of a run that could not build the filter (or of the previous plugin
    ///     version), so it is rebuilt with the filters. A row's failure does not abort the batch.
    /// </summary>
    /// <param name="document">The document the views are created in.</param>
    /// <param name="rows">The planned check views, one per classifier code.</param>
    /// <param name="codeParameterName">
    ///     The text parameter that stores the classifier code. Every position category is filtered by
    ///     it, so it may be a type parameter even in a multi-category position.
    /// </param>
    /// <param name="progress">Optional progress callback: the processed and total view counts.</param>
    public IReadOnlyList<CheckViewOutcome> CreateViews(
        Document document,
        IReadOnlyList<CheckViewSpec> rows,
        string codeParameterName,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (rows is null) throw new ArgumentNullException(nameof(rows));
        if (string.IsNullOrWhiteSpace(codeParameterName))
            throw new ArgumentException("Имя параметра кода не задано.", nameof(codeParameterName));

        var started = Stopwatch.StartNew();
        _logger.LogInformation("CodeSchedules: создание проверочных видов начато — видов: {Count}.", rows.Count);

        var existingNames = ListExistingViewNames(document);
        var categories = ResolveCategories(document, rows);
        var filterBuilder = new CheckViewFilterBuilder(document, codeParameterName);
        var outcomes = new List<CheckViewOutcome>(rows.Count);

        using var transaction = new Transaction(document, "CodeSchedules: Create check views");
        transaction.Start();

        if (rows.Count > 0)
            progress?.Invoke(new ProgressReport("Подготовка…", 0, rows.Count));

        var processed = 0;
        foreach (var row in rows)
        {
            processed++;
            outcomes.Add(CreateOutcome(document, existingNames, filterBuilder, categories, row));
            ReportProgress(progress, processed, rows.Count);
        }

        // The creation loop is over: the commit is the last phase and Revit can surface a warning
        // dialog here — the bar must not sit at 100% pretending the run is done.
        progress?.Invoke(new ProgressReport("Фиксация изменений…", rows.Count, rows.Count));
        transaction.Commit();

        _logger.LogInformation(
            "CodeSchedules: создание проверочных видов завершено за {Elapsed} мс — создано: {Created}, без фильтра: {WithoutFilter}, уже существуют: {AlreadyExists}, ошибок: {Failed}.",
            started.ElapsedMilliseconds,
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Created),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.CreatedWithoutFilter),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.AlreadyExists),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Failed));

        return outcomes;
    }

    /// <summary>
    ///     Reports the iteration counter: a view that already exists advances the bar too.
    /// </summary>
    private static void ReportProgress(Action<ProgressReport>? progress, int processed, int total) =>
        progress?.Invoke(new ProgressReport($"Виды: {processed}/{total}", processed, total));

    /// <summary>
    ///     Creates one row's view unless its name is taken. Two codes may sanitize to the same view
    ///     name; the first created view wins the name. An existing check view without a single filter
    ///     is rebuilt, so a repeat run actually applies the filters to the views created by the
    ///     previous plugin version; an existing filtered view is never touched.
    /// </summary>
    private CheckViewOutcome CreateOutcome(
        Document document,
        HashSet<string> existingNames,
        CheckViewFilterBuilder filterBuilder,
        CategoryResolution categories,
        CheckViewSpec row)
    {
        var positionCategoryIds = PositionCategoryIds(row, categories);

        View? unfilteredView = null;
        if (existingNames.Contains(row.ViewName))
        {
            unfilteredView = FindUnfilteredCheckView(document, row.ViewName);
            if (unfilteredView is null)
                return new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.AlreadyExists, string.Empty);

            _logger.LogInformation(
                "CodeSchedules: вид «{ViewName}» существует без фильтра — пересоздаю с фильтрами.", row.ViewName);
        }

        var outcome = CreateView(document, filterBuilder, positionCategoryIds, row, unfilteredView);

        if (outcome.Status is CheckViewOutcomeStatus.Created or CheckViewOutcomeStatus.CreatedWithoutFilter)
            existingNames.Add(row.ViewName);

        if (outcome.Status == CheckViewOutcomeStatus.Created && positionCategoryIds is not null)
        {
            var fallbackNames = row.CategoryNames.Where(categories.IsFallback).ToList();
            if (fallbackNames.Count > 0)
                return new CheckViewOutcome(
                    outcome.Key, outcome.Status,
                    JoinNotes(categories.FallbackNote(document, fallbackNames, positionCategoryIds), outcome.Message));
        }

        return outcome;
    }

    /// <summary>
    ///     The existing regular 3D view with the planned name when it carries no view filter at all,
    ///     or null otherwise — no such view, a filtered view that a repeat run must keep untouched, or
    ///     a view with its own template (such a view is not the left-over shape of the plugin's
    ///     previous version and may be a user's view).
    /// </summary>
    private static View? FindUnfilteredCheckView(Document document, string viewName)
    {
        var view = document.CollectElements()
            .OfClass<View3D>()
            .ToElements()
            .Cast<View3D>()
            .FirstOrDefault(candidate => !candidate.IsTemplate
                && string.Equals(candidate.Name, viewName, StringComparison.OrdinalIgnoreCase));

        return view is not null
               && view.ViewTemplateId == ElementId.InvalidElementId
               && view.GetFilters().Count == 0
            ? view
            : null;
    }

    /// <summary>
    ///     Joins the notes of one outcome: the fallback category note and the note about the
    ///     categories that stayed without a filter.
    /// </summary>
    private static string JoinNotes(string first, string second)
    {
        if (first.Length == 0) return second;
        return second.Length == 0 ? first : first + " " + second;
    }

    private CategoryResolution ResolveCategories(Document document, IReadOnlyList<CheckViewSpec> rows)
    {
        var names = rows
            .SelectMany(row => row.CategoryNames)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return _categories.Resolve(document, names);
    }

    /// <summary>
    ///     The position's category ids with every name expanded to its direct id or fallback set, or
    ///     null when at least one name does not resolve — the filter then falls back to the
    ///     categories the code parameter is bound to.
    /// </summary>
    private static IReadOnlyList<ElementId>? PositionCategoryIds(
        CheckViewSpec row,
        CategoryResolution categories)
    {
        var ids = new List<ElementId>(row.CategoryNames.Count);
        foreach (var name in row.CategoryNames)
        {
            var nameIds = categories.IdsFor(name);
            if (nameIds.Count == 0) return null;
            foreach (var id in nameIds)
            {
                if (!ids.Contains(id)) ids.Add(id);
            }
        }

        return ids;
    }
}
