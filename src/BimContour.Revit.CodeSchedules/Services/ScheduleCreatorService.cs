using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.CodeSchedules.Core.Schedules;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     Creates the schedules of the loaded classifier table: one single- or multi-category schedule per
///     classifier code and one single-category schedule per Revit category. Every schedule starts
///     with the mandatory family, type and count fields, then the checked parameters; a code
///     schedule adds the classifier code as an equality filter. Schedules whose name already exists
///     are skipped. Each spec runs in its own subtransaction, so a failed position does not roll
///     back the rest of the run.
/// </summary>
public sealed partial class ScheduleCreatorService
{
    private readonly CategoryResolver _categories;
    private readonly ILogger<ScheduleCreatorService> _logger;

    public ScheduleCreatorService(CategoryResolver categories, ILogger<ScheduleCreatorService> logger)
    {
        _categories = categories;
        _logger = logger;
    }

    /// <summary>
    ///     Creates the schedules for the specs.
    /// </summary>
    /// <param name="document">The document the schedules are created in.</param>
    /// <param name="specs">The specs to create.</param>
    /// <param name="codeParameterName">
    ///     The name of the text parameter that stores the classifier code. It follows the mandatory
    ///     family, type and count fields of every single-category code schedule and is the filter
    ///     field.
    /// </param>
    /// <param name="multiCategoryCodeParameterName">
    ///     The name of the instance parameter used in multi-category schedules instead of
    ///     <paramref name="codeParameterName" />: a type parameter is not schedulable there.
    /// </param>
    /// <param name="skipExisting">Whether schedules whose name already exists are skipped.</param>
    /// <param name="report">Optional progress callback: the current spec name, processed and total.</param>
    /// <returns>The per-spec outcomes.</returns>
    public ScheduleCreationResult Create(
        Document document,
        IReadOnlyList<ScheduleSpec> specs,
        string codeParameterName,
        string multiCategoryCodeParameterName,
        bool skipExisting,
        Action<string, int, int>? report = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (specs is null) throw new ArgumentNullException(nameof(specs));
        if (string.IsNullOrWhiteSpace(codeParameterName))
            throw new ArgumentException("Имя параметра кода не задано.", nameof(codeParameterName));
        if (string.IsNullOrWhiteSpace(multiCategoryCodeParameterName))
            throw new ArgumentException("Имя параметра кода для мультикатегорийных спецификаций не задано.", nameof(multiCategoryCodeParameterName));

        var existingNames = CollectExistingNames(document);

        // The category index is built once for the whole batch, not once per single-category position.
        var categories = ResolveCategories(document, specs);

        var outcomes = new List<ScheduleOutcome>(specs.Count);

        using var transactionGroup = new TransactionGroup(document, "CodeSchedules: Создание спецификаций");
        transactionGroup.Start();

        using var transaction = new Transaction(document, "CodeSchedules: Создание спецификаций");
        transaction.Start();

        for (var index = 0; index < specs.Count; index++)
        {
            var spec = specs[index];
            report?.Invoke(spec.Name, index, specs.Count);

            var scheduleName = ReserveName(spec.Name, skipExisting, existingNames);
            if (scheduleName is null)
            {
                outcomes.Add(new ScheduleOutcome(spec.Name, ScheduleOutcomeStatus.Skipped,
                    "Спецификация с таким именем уже есть в модели."));
                continue;
            }

            outcomes.Add(CreateOne(document, spec, scheduleName, categories,
                codeParameterName, multiCategoryCodeParameterName));
        }

        CommitBatch(transaction, transactionGroup, outcomes, report, specs.Count);
        return new ScheduleCreationResult(outcomes);
    }

    private CategoryResolution ResolveCategories(Document document, IReadOnlyList<ScheduleSpec> specs)
    {
        var uniqueNames = specs
            .SelectMany(spec => spec.CategoryNames)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return _categories.Resolve(document, uniqueNames);
    }

    private ScheduleOutcome CreateOne(
        Document document,
        ScheduleSpec spec,
        string scheduleName,
        CategoryResolution categories,
        string codeParameterName,
        string multiCategoryCodeParameterName)
    {
        using var subTransaction = new SubTransaction(document);

        try
        {
            subTransaction.Start();

            var positionIds = PositionCategoryIds(spec, categories);

            List<string> notes;
            if (spec.CategoryNames.Count == 1)
            {
                if (positionIds.Count == 0)
                    throw new InvalidOperationException($"Категория Revit не найдена: {spec.CategoryNames[0]}.");

                if (positionIds.Count == 1)
                {
                    notes = CreateAndFill(document, spec, positionIds[0], scheduleName, codeParameterName);
                }
                else if (spec.Code is not null)
                {
                    // The Revit API cannot limit a multi-category schedule to a chosen category set:
                    // the schedule covers all categories and the code filter narrows it to the position.
                    // The filter runs on the instance code parameter: the type parameter is not
                    // schedulable in a multi-category schedule.
                    notes = CreateAndFill(document, spec, ElementId.InvalidElementId, scheduleName, multiCategoryCodeParameterName);
                    notes.Insert(0, FallbackNote(document, spec, positionIds, categories));
                }
                else
                {
                    throw new InvalidOperationException(
                        "Позиция без кода занимает несколько категорий — спецификации по коду создать нельзя.");
                }
            }
            else if (spec.Code is not null)
            {
                notes = CreateAndFill(document, spec, ElementId.InvalidElementId, scheduleName, multiCategoryCodeParameterName);
                if (spec.CategoryNames.Any(categories.IsFallback))
                    notes.Insert(0, FallbackNote(document, spec, positionIds, categories));
            }
            else
            {
                throw new InvalidOperationException(
                    "Позиция без кода занимает несколько категорий — спецификации по коду создать нельзя.");
            }

            if (!string.Equals(scheduleName, spec.Name, StringComparison.OrdinalIgnoreCase))
                notes.Insert(0, $"Имя «{spec.Name}» занято — спецификация создана с именем «{scheduleName}».");

            subTransaction.Commit();
            if (subTransaction.GetStatus() != TransactionStatus.Committed)
                throw new InvalidOperationException("Revit откатил создание спецификации.");

            return new ScheduleOutcome(spec.Name, ScheduleOutcomeStatus.Created, string.Join(" ", notes), scheduleName);
        }
        catch (Exception exception)
        {
            if (subTransaction.HasStarted()) subTransaction.RollBack();
            return new ScheduleOutcome(spec.Name, ScheduleOutcomeStatus.Failed, exception.Message);
        }
    }

    /// <summary>
    ///     The position's category ids: every category name expands to its direct id or to its
    ///     fallback set, deduplicated.
    /// </summary>
    private static List<ElementId> PositionCategoryIds(ScheduleSpec spec, CategoryResolution categories)
    {
        var ids = new List<ElementId>();
        foreach (var name in spec.CategoryNames)
        {
            foreach (var id in categories.IdsFor(name))
            {
                if (!ids.Contains(id)) ids.Add(id);
            }
        }

        return ids;
    }

    /// <summary>
    ///     The note that the position's category fell back: the names that fell back and the
    ///     categories the schedule spans instead.
    /// </summary>
    private static string FallbackNote(
        Document document,
        ScheduleSpec spec,
        IReadOnlyList<ElementId> positionIds,
        CategoryResolution categories)
    {
        var fallbackNames = spec.CategoryNames.Where(categories.IsFallback).ToList();
        return categories.FallbackNote(document, fallbackNames, positionIds);
    }

    private static List<string> CreateAndFill(
        Document document, ScheduleSpec spec, ElementId categoryId, string name, string codeParameterName)
    {
        var schedule = ViewSchedule.CreateSchedule(document, categoryId);
        schedule.Name = name;
        CheckGroupMarker.Mark(document, schedule);

        var definition = schedule.Definition;
        var schedulableFields = definition.GetSchedulableFields();

        var missingFields = new List<string>();
        var addedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddRequiredFields(document, definition, schedulableFields, addedNames, missingFields);

        var fieldNames = new List<string>();
        if (spec.Code is not null) fieldNames.Add(codeParameterName);
        fieldNames.AddRange(spec.FieldNames.Where(field =>
            !string.Equals(field, codeParameterName, StringComparison.OrdinalIgnoreCase)));

        AddParameterFields(document, definition, schedulableFields, fieldNames, addedNames, missingFields);

        var notes = new List<string>(spec.Warnings);
        if (spec.Code is not null)
        {
            var codeFieldId = FieldId(definition, codeParameterName);
            if (codeFieldId == ScheduleFieldId.InvalidScheduleFieldId)
            {
                notes.Add($"Параметр «{codeParameterName}» недоступен — спецификация создана без фильтра по коду.");
            }
            else
            {
                definition.AddFilter(new ScheduleFilter(codeFieldId, ScheduleFilterType.Equal, spec.Code));
            }
        }

        if (missingFields.Count > 0)
            notes.Add("Недоступные поля пропущены: " + string.Join(", ", missingFields) + ".");

        return notes;
    }
}
