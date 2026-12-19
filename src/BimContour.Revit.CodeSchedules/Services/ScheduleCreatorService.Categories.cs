using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.CodeSchedules.Core.Categories;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     The category-schedule half of <see cref="ScheduleCreatorService" />: one single-category
///     schedule per «Категория Revit» of the table. A category schedule shows every element of its
///     category — no classifier code filter — starting with the code, the combined family-and-type
///     field and the count, then the parameters the table checks for the category's rows.
/// </summary>
public sealed partial class ScheduleCreatorService
{
    /// <summary>
    ///     Creates the schedules for the category specs.
    /// </summary>
    /// <param name="document">The document the schedules are created in.</param>
    /// <param name="specs">The category specs to create.</param>
    /// <param name="codeParameterName">
    ///     The name of the text parameter that stores the classifier code. It is the first field of
    ///     every category schedule; when the category's schedule cannot expose it, the note tells
    ///     which fields were skipped.
    /// </param>
    /// <param name="skipExisting">Whether schedules whose name already exists are skipped.</param>
    /// <param name="report">Optional progress callback: the current spec name, processed and total.</param>
    /// <returns>The per-spec outcomes.</returns>
    public ScheduleCreationResult CreateForCategories(
        Document document,
        IReadOnlyList<CategoryScheduleSpec> specs,
        string codeParameterName,
        bool skipExisting,
        Action<string, int, int>? report = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (specs is null) throw new ArgumentNullException(nameof(specs));
        if (string.IsNullOrWhiteSpace(codeParameterName))
            throw new ArgumentException("Имя параметра кода не задано.", nameof(codeParameterName));

        var existingNames = CollectExistingNames(document);
        var categories = _categories.Resolve(document, specs
            .Select(spec => spec.CategoryName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList());

        var outcomes = new List<ScheduleOutcome>(specs.Count);

        using var transactionGroup = new TransactionGroup(document, "CodeSchedules: Создание спецификаций категорий");
        transactionGroup.Start();

        using var transaction = new Transaction(document, "CodeSchedules: Создание спецификаций категорий");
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

            outcomes.Add(CreateCategoryOne(document, spec, scheduleName, categories, codeParameterName));
        }

        CommitBatch(transaction, transactionGroup, outcomes, report, specs.Count);
        return new ScheduleCreationResult(outcomes);
    }

    private ScheduleOutcome CreateCategoryOne(
        Document document,
        CategoryScheduleSpec spec,
        string scheduleName,
        CategoryResolution categories,
        string codeParameterName)
    {
        using var subTransaction = new SubTransaction(document);

        try
        {
            subTransaction.Start();

            if (categories.IsFallback(spec.CategoryName))
            {
                // The fallback cannot be one category: «Витражи» becomes panels + mullions (or only
                // one of them in a partial model), and the API cannot limit a schedule to a chosen
                // set. A category schedule is therefore impossible for such a name.
                var fallbackIds = categories.IdsFor(spec.CategoryName);
                throw new InvalidOperationException(
                    $"Категория «{spec.CategoryName}» отсутствует в модели — вместо неё Revit предлагает категории ({CategoryNames(document, fallbackIds)}). Спецификацию по категории создать нельзя.");
            }

            var categoryIds = categories.IdsFor(spec.CategoryName);
            if (categoryIds.Count == 0)
                throw new InvalidOperationException($"Категория Revit не найдена: «{spec.CategoryName}».");
            if (categoryIds.Count > 1)
            {
                throw new InvalidOperationException(
                    $"Категория «{spec.CategoryName}» соответствует нескольким категориям Revit ({CategoryNames(document, categoryIds)}). Спецификацию по категории создать нельзя.");
            }

            var notes = CreateCategorySchedule(document, spec, categoryIds[0], scheduleName, codeParameterName);
            if (!string.Equals(scheduleName, spec.Name, StringComparison.OrdinalIgnoreCase))
                notes.Insert(0, $"Имя «{spec.Name}» занято — спецификация создана с именем «{scheduleName}».");

            subTransaction.Commit();
            if (subTransaction.GetStatus() != TransactionStatus.Committed)
                throw new InvalidOperationException("Revit откатил создание спецификации.");

            return new ScheduleOutcome(
                spec.Name, ScheduleOutcomeStatus.Created, string.Join(" ", notes), scheduleName);
        }
        catch (Exception exception)
        {
            if (subTransaction.HasStarted()) subTransaction.RollBack();
            return new ScheduleOutcome(spec.Name, ScheduleOutcomeStatus.Failed, exception.Message);
        }
    }

    /// <summary>
    ///     Creates the single-category schedule and fills it: the code, the combined family-and-type
    ///     field and count first, then the parameters of the table. There is no filter: the schedule
    ///     shows the whole category.
    /// </summary>
    private static List<string> CreateCategorySchedule(
        Document document,
        CategoryScheduleSpec spec,
        ElementId categoryId,
        string scheduleName,
        string codeParameterName)
    {
        var schedule = ViewSchedule.CreateSchedule(document, categoryId);
        schedule.Name = scheduleName;
        CheckGroupMarker.Mark(document, schedule);

        var definition = schedule.Definition;
        var schedulableFields = definition.GetSchedulableFields();

        var missingFields = new List<string>();
        var addedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddCategoryRequiredFields(document, definition, schedulableFields, addedNames, missingFields, codeParameterName);
        AddParameterFields(document, definition, schedulableFields, spec.FieldNames, addedNames, missingFields);

        var notes = new List<string>();
        if (missingFields.Count > 0)
            notes.Add("Недоступные поля пропущены: " + string.Join(", ", missingFields) + ".");

        return notes;
    }

    /// <summary>
    ///     The session names of the categories behind the ids, for the failure message.
    /// </summary>
    private static string CategoryNames(Document document, IReadOnlyList<ElementId> ids)
        => string.Join(", ", ids
            .Select(id => Category.GetCategory(document, id)?.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => $"«{name}»"));
}
