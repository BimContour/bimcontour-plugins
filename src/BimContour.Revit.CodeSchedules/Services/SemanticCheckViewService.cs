using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.CodeSchedules.Core.Naming;
using BimContour.Revit.CodeSchedules.Core.SemanticModel;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     The result of creating (or refreshing) a check view of a report position.
/// </summary>
public sealed class SemanticCheckViewOutcome
{
    public SemanticCheckViewOutcome(
        string viewName,
        ElementId? viewId,
        int total,
        int complete,
        int partial,
        int empty,
        string message)
    {
        ViewName = viewName ?? string.Empty;
        ViewId = viewId;
        Total = total;
        Complete = complete;
        Partial = partial;
        Empty = empty;
        Message = message ?? string.Empty;
    }

    /// <summary>The created view name.</summary>
    public string ViewName { get; }

    /// <summary>The created view id, or null on failure.</summary>
    public ElementId? ViewId { get; }

    /// <summary>How many elements the view shows.</summary>
    public int Total { get; }

    /// <summary>How many of them are fully filled.</summary>
    public int Complete { get; }

    /// <summary>How many of them are partially filled.</summary>
    public int Partial { get; }

    /// <summary>How many of them are not filled at all.</summary>
    public int Empty { get; }

    /// <summary>A user-facing note; empty on success.</summary>
    public string Message { get; }

    /// <summary>Whether the view was created or refreshed.</summary>
    public bool Succeeded => ViewId is not null;
}

/// <summary>
///     Creates the 3D check view of a report position: only the matched elements stay visible and
///     they are coloured by their fill status — green for fully filled, yellow for partially filled
///     and red for not filled.
/// </summary>
/// <remarks>
///     The view is built from selection filters, one per status plus one for every other element of
///     the document. A selection filter contains the exact element ids, so the view is precise even
///     for the model's mixed rules (type parameters, instance parameters, names and categories),
///     and the status colours are filter overrides — no per-element overrides are needed. The
///     «остальные» filter is applied with hidden visibility, which isolates the article.
/// </remarks>
public sealed class SemanticCheckViewService
{
    /// <summary>The prefix of the plugin's check view names.</summary>
    public const string ViewNamePrefix = "Проверка по статье: ";

    private const string FilterNameSeparator = " — ";

    private static readonly Color CompleteColor = new(46, 160, 67);
    private static readonly Color PartialColor = new(255, 193, 7);
    private static readonly Color EmptyColor = new(220, 53, 69);

    private readonly SemanticModelMatcher _matcher;
    private readonly ILogger<SemanticCheckViewService> _logger;

    public SemanticCheckViewService(SemanticModelMatcher matcher, ILogger<SemanticCheckViewService> logger)
    {
        _matcher = matcher ?? throw new ArgumentNullException(nameof(matcher));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Creates or refreshes the check view of the position. The evaluation is optional: the
    ///     specification tab passes the evaluation it already computed, while the check views tab
    ///     lets the service read the model itself.
    /// </summary>
    public SemanticCheckViewOutcome Create(
        Document document,
        ReportPosition position,
        PositionEvaluation? evaluation = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (position is null) throw new ArgumentNullException(nameof(position));

        var started = Stopwatch.StartNew();
        var evaluated = evaluation ?? _matcher.MatchPosition(document, position);
        if (evaluated.Total == 0)
        {
            return new SemanticCheckViewOutcome(
                string.Empty, null, 0, 0, 0, 0,
                "По статье не найдено ни одного элемента — вид проверки создавать не из чего.");
        }

        var baseName = RevitNameSanitizer.Sanitize(
            ViewNamePrefix + Shorten(position.DisplayName, 120), ViewNamePrefix + position.DisplayName);

        using var transaction = new Transaction(document, "CodeSchedules: вид проверки по статье");
        transaction.Start();
        try
        {
            RemoveStaleFilters(document, baseName);
            var view = FindCheckView(document, baseName)
                       ?? CreateView(document, UniqueViewName(document, baseName));

            // A reused check view may have received a template from the user; the template would
            // override the status filters, so the view has to own them directly.
            view.ViewTemplateId = ElementId.InvalidElementId;
            view.SetCategoryHidden(BuiltInCategory.OST_RvtLinks.ToElementId(), true);
            view.SetCategoryHidden(BuiltInCategory.OST_VolumeOfInterest.ToElementId(), true);
            RemovePluginFilters(document, view, baseName);
            ApplyFilters(document, view, evaluated);

            transaction.Commit();
            _logger.LogInformation(
                "CodeSchedules: вид проверки «{ViewName}» обновлён за {Elapsed} мс — элементов: {Total}, полностью: {Complete}, частично: {Partial}, не заполнено: {Empty}.",
                view.Name, started.ElapsedMilliseconds, evaluated.Total, evaluated.CompleteCount,
                evaluated.PartialCount, evaluated.EmptyCount);

            return new SemanticCheckViewOutcome(
                view.Name, view.Id, evaluated.Total, evaluated.CompleteCount,
                evaluated.PartialCount, evaluated.EmptyCount, string.Empty);
        }
        catch (Exception exception)
        {
            if (transaction.HasStarted()) transaction.RollBack();
            _logger.LogError(exception, "CodeSchedules: не удалось создать вид проверки по статье «{Position}».", position.DisplayName);
            return new SemanticCheckViewOutcome(
                string.Empty, null, evaluated.Total, evaluated.CompleteCount,
                evaluated.PartialCount, evaluated.EmptyCount,
                "Не удалось создать вид проверки: " + exception.Message);
        }
    }

    /// <summary>Activates an existing check view.</summary>
    public bool Open(UIDocument uiDocument, ElementId viewId)
    {
        if (uiDocument is null) throw new ArgumentNullException(nameof(uiDocument));

        var view = uiDocument.Document.GetElement(viewId) as View;
        if (view is null) return false;

        uiDocument.RequestViewChange(view);
        return true;
    }

    private View? FindCheckView(Document document, string baseName)
    {
        return document.CollectElements()
            .OfClass<View3D>()
            .ToElements()
            .Cast<View3D>()
            .FirstOrDefault(view => !view.IsTemplate
                                    && (string.Equals(view.Name, baseName, StringComparison.OrdinalIgnoreCase)
                                        || view.Name.StartsWith(baseName + " (", StringComparison.OrdinalIgnoreCase)));
    }

    private View3D CreateView(Document document, string name)
    {
        var familyType = document.CollectElements()
            .OfClass<ViewFamilyType>()
            .ToElements()
            .Cast<ViewFamilyType>()
            .FirstOrDefault(candidate => candidate.ViewFamily == ViewFamily.ThreeDimensional);
        if (familyType is null)
            throw new InvalidOperationException("В документе нет типа вида «3D».");

        var view = View3D.CreateIsometric(document, familyType.Id);
        view.Name = name;
        view.ViewTemplateId = ElementId.InvalidElementId;
        view.SetCategoryHidden(BuiltInCategory.OST_RvtLinks.ToElementId(), true);
        view.SetCategoryHidden(BuiltInCategory.OST_VolumeOfInterest.ToElementId(), true);
        CheckGroupMarker.Mark(document, view);
        return view;
    }

    private string UniqueViewName(Document document, string baseName)
    {
        var existing = new HashSet<string>(
            document.CollectElements().OfClass<View>().ToElements().Select(view => view.Name),
            StringComparer.OrdinalIgnoreCase);

        if (!existing.Contains(baseName)) return baseName;

        var index = 2;
        while (existing.Contains(baseName + " (" + index + ")")) index++;
        return baseName + " (" + index + ")";
    }

    private static void RemoveStaleFilters(Document document, string baseName)
    {
        var stale = document.CollectElements()
            .OfClass<SelectionFilterElement>()
            .ToElements()
            .Cast<SelectionFilterElement>()
            .Where(filter => filter.Name.StartsWith(baseName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var filter in stale)
        {
            // A filter that is still assigned to another view is user data; only delete the
            // plugin's own filters, which we are about to recreate with new element sets.
            document.Delete(filter.Id);
        }
    }

    private static void RemovePluginFilters(Document document, View view, string baseName)
    {
        foreach (var filterId in view.GetFilters().ToList())
        {
            var filter = document.GetElement(filterId) as SelectionFilterElement;
            if (filter is null) continue;
            if (!filter.Name.StartsWith(baseName, StringComparison.OrdinalIgnoreCase)) continue;

            view.RemoveFilter(filterId);
        }
    }

    private static void ApplyFilters(Document document, View view, PositionEvaluation evaluation)
    {
        var solidFillId = SolidFillPatternId(document);
        var matched = new HashSet<long>(evaluation.Elements.Select(element => element.ElementId));
        var complete = evaluation.Elements
            .Where(element => element.Status == ElementFillStatus.Complete)
            .Select(element => element.ElementId)
            .ToList();
        var partial = evaluation.Elements
            .Where(element => element.Status == ElementFillStatus.Partial)
            .Select(element => element.ElementId)
            .ToList();
        var empty = evaluation.Elements
            .Where(element => element.Status is ElementFillStatus.Empty or ElementFillStatus.NoRequirements)
            .Select(element => element.ElementId)
            .ToList();

        AddStatusFilter(document, view, solidFillId, "заполнено", complete, CompleteColor);
        AddStatusFilter(document, view, solidFillId, "частично", partial, PartialColor);
        AddStatusFilter(document, view, solidFillId, "не заполнено", empty, EmptyColor);

        var others = evaluation.CandidateElementIds
            .Where(id => !matched.Contains(id))
            .Distinct()
            .ToList();
        if (others.Count == 0) return;

        var filter = SelectionFilterElement.Create(
            document, UniqueFilterName(document, view.Name + FilterNameSeparator + "остальные"));
        filter.SetElementIds(others.Select(ElementIdCompat.From).ToList());
        view.AddFilter(filter.Id);
        view.SetFilterVisibility(filter.Id, false);
    }

    private static void AddStatusFilter(
        Document document,
        View view,
        ElementId solidFillId,
        string label,
        IReadOnlyList<long> elementIds,
        Color color)
    {
        if (elementIds.Count == 0) return;

        var filter = SelectionFilterElement.Create(
            document, UniqueFilterName(document, view.Name + FilterNameSeparator + label));
        filter.SetElementIds(elementIds.Select(ElementIdCompat.From).ToList());

        view.AddFilter(filter.Id);
        view.SetFilterVisibility(filter.Id, true);
        view.SetFilterOverrides(filter.Id, Overrides(color, solidFillId));
    }

    private static OverrideGraphicSettings Overrides(Color color, ElementId solidFillId)
    {
        var overrides = new OverrideGraphicSettings();
        overrides.SetProjectionLineColor(color);
        overrides.SetSurfaceForegroundPatternColor(color);
        overrides.SetCutForegroundPatternColor(color);

        if (solidFillId != ElementId.InvalidElementId)
        {
            overrides.SetSurfaceForegroundPatternId(solidFillId);
            overrides.SetCutForegroundPatternId(solidFillId);
        }

        return overrides;
    }

    private static ElementId SolidFillPatternId(Document document)
    {
        var pattern = document.CollectElements()
            .OfClass<FillPatternElement>()
            .ToElements()
            .Cast<FillPatternElement>()
            .FirstOrDefault(candidate => candidate.GetFillPattern().IsSolidFill);

        return pattern?.Id ?? ElementId.InvalidElementId;
    }

    private static string UniqueFilterName(Document document, string name)
    {
        var sanitized = RevitNameSanitizer.Sanitize(name, name);
        var existing = new HashSet<string>(
            document.CollectElements().OfClass<SelectionFilterElement>().ToElements().Select(filter => filter.Name)
                .Concat(document.CollectElements().OfClass<ParameterFilterElement>().ToElements().Select(filter => filter.Name)),
            StringComparer.OrdinalIgnoreCase);

        if (!existing.Contains(sanitized)) return sanitized;

        var index = 2;
        while (existing.Contains(sanitized + " (" + index + ")")) index++;
        return sanitized + " (" + index + ")";
    }

    private static string Shorten(string text, int length) =>
        text.Length <= length ? text : text.Substring(0, Math.Max(1, length - 1)) + "…";
}
