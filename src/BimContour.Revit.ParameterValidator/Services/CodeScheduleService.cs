using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.ParameterValidator.Core.Classification;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.ParameterValidator.Services;

/// <summary>
///     Opens the schedule of a classifier code, creating it on demand. The schedule is a
///     single-category one, named «&lt;Код&gt; &lt;Описание&gt;» exactly like CodeSchedules names
///     its schedules, so both plugins find each other's output: the family, type and count fields
///     come first, then the code field with the equality filter on the code. A code spread over
///     several categories has no single-category schedule (a multi-category schedule cannot filter
///     by the type code), so creation is refused there.
/// </summary>
public sealed class CodeScheduleService
{
    private static readonly ClassifierTableReader TableReader = new();

    private readonly ILogger<CodeScheduleService> _logger;

    public CodeScheduleService(ILogger<CodeScheduleService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Opens the schedule of the code, creating it when the document has none. Runs on the Revit
    ///     thread; the outcome message goes to the caller's status line.
    /// </summary>
    /// <param name="uiDocument">The document the schedule lives in; the caller captures it on the UI thread.</param>
    /// <param name="tableFilePath">The classifier table path, for the code's description in the schedule name.</param>
    /// <param name="codeParameterName">The name of the type parameter that stores the classifier code.</param>
    /// <param name="code">The code of the selected elements.</param>
    /// <param name="elementIds">The ids of the selected elements; they must share one category.</param>
    /// <returns>The outcome message shown in the action bar.</returns>
    public string OpenForCode(
        UIDocument uiDocument,
        string tableFilePath,
        string codeParameterName,
        string code,
        IReadOnlyList<ElementId> elementIds)
    {
        var name = ScheduleName(tableFilePath, code);

        // An existing schedule wins (a regular one over a template), like the CodeSchedules «Открыть».
        var existing = FindSchedule(uiDocument.Document, name);
        if (existing is not null)
        {
            uiDocument.RequestViewChange(existing);
            _logger.LogInformation("ParameterValidator: открыта спецификация «{Name}».", existing.Name);
            return $"Спецификация «{existing.Name}» открыта.";
        }

        var categoryIds = elementIds
            .Select(id => uiDocument.Document.GetElement(id)?.Category?.Id)
            .Where(categoryId => categoryId is not null && categoryId != ElementId.InvalidElementId)
            .Distinct()
            .ToList();
        if (categoryIds.Count != 1)
        {
            return categoryIds.Count == 0
                ? "Не удалось определить категорию выбранных элементов."
                : "Элементы относятся к нескольким категориям — спецификация по коду не создаётся автоматически.";
        }

        try
        {
            using var transaction = new Transaction(uiDocument.Document, "ParameterValidator: Create code schedule");
            transaction.Start();

            var schedule = ViewSchedule.CreateSchedule(uiDocument.Document, categoryIds[0]);
            schedule.Name = name;
            CheckGroupMarker.Mark(uiDocument.Document, schedule);

            var notes = FillSchedule(uiDocument.Document, schedule, codeParameterName, code);

            transaction.Commit();
            uiDocument.RequestViewChange(schedule);

            var message = $"Спецификация «{name}» создана и открыта.";
            if (notes.Count > 0) message += " " + string.Join(" ", notes);
            return message;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ParameterValidator: не удалось создать спецификацию «{Name}».", name);
            return $"Не удалось создать спецификацию: {exception.Message}";
        }
    }

    /// <summary>
    ///     Adds the columns every created schedule starts with (family, type, count), then the code
    ///     field and its equality filter. Returns the non-blocking notes: fields that Revit refused.
    /// </summary>
    private static List<string> FillSchedule(
        Document document,
        ViewSchedule schedule,
        string codeParameterName,
        string code)
    {
        var definition = schedule.Definition;
        var schedulableFields = definition.GetSchedulableFields();
        var addedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var missingFields = new List<string>();

        AddRequiredParameterField(document, definition, schedulableFields,
            BuiltInParameter.ELEM_FAMILY_PARAM, "Семейство", addedNames, missingFields);
        AddRequiredParameterField(document, definition, schedulableFields,
            BuiltInParameter.ELEM_TYPE_PARAM, "Типоразмер", addedNames, missingFields);

        try
        {
            var countField = definition.AddField(ScheduleFieldType.Count);
            addedNames.Add(countField.GetName());
        }
        catch (Exception)
        {
            AddMissing(missingFields, "Число");
        }

        var notes = new List<string>();
        var schedulableCode = schedulableFields.FirstOrDefault(candidate =>
            string.Equals(candidate.GetName(document), codeParameterName, StringComparison.OrdinalIgnoreCase));
        if (schedulableCode is null || !schedulableCode.IsValidObject)
        {
            notes.Add($"Параметр «{codeParameterName}» недоступен — спецификация создана без фильтра по коду.");
        }
        else
        {
            definition.AddField(schedulableCode);
            addedNames.Add(schedulableCode.GetName(document));

            var fieldId = FieldId(definition, codeParameterName);
            if (fieldId != ScheduleFieldId.InvalidScheduleFieldId)
                definition.AddFilter(new ScheduleFilter(fieldId, ScheduleFilterType.Equal, code));
        }

        if (missingFields.Count > 0)
            notes.Add("Недоступные поля пропущены: " + string.Join(", ", missingFields) + ".");

        return notes;
    }

    private static void AddRequiredParameterField(
        Document document,
        ScheduleDefinition definition,
        IList<SchedulableField> schedulableFields,
        BuiltInParameter builtInParameter,
        string name,
        ISet<string> addedNames,
        List<string> missingFields)
    {
        var schedulable = schedulableFields.FirstOrDefault(candidate =>
            candidate.ParameterId.IsParameter(builtInParameter));
        if (schedulable is null || !schedulable.IsValidObject)
        {
            AddMissing(missingFields, name);
            return;
        }

        definition.AddField(schedulable);
        addedNames.Add(schedulable.GetName(document));
    }

    private static void AddMissing(List<string> missingFields, string name)
    {
        if (missingFields.Any(existing => string.Equals(existing, name, StringComparison.OrdinalIgnoreCase)))
            return;

        missingFields.Add(name);
    }

    private static ScheduleFieldId FieldId(ScheduleDefinition definition, string name)
    {
        for (var index = 0; index < definition.GetFieldCount(); index++)
        {
            if (string.Equals(definition.GetField(index).GetName(), name, StringComparison.OrdinalIgnoreCase))
                return definition.GetField(index).FieldId;
        }

        return ScheduleFieldId.InvalidScheduleFieldId;
    }

    private static ViewSchedule? FindSchedule(Document document, string name)
    {
        ViewSchedule? template = null;
        foreach (var schedule in document.CollectElements().OfClass<ViewSchedule>().ToElements())
        {
            if (schedule is not ViewSchedule { IsTitleblockRevisionSchedule: false } regularSchedule) continue;
            if (!string.Equals(regularSchedule.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            if (!regularSchedule.IsTemplate) return regularSchedule;
            template ??= regularSchedule;
        }

        return template;
    }

    /// <summary>The CodeSchedules naming «&lt;Код&gt; &lt;Описание&gt;»; the code alone when the table is unreadable.</summary>
    private static string ScheduleName(string tableFilePath, string code)
    {
        try
        {
            var table = TableReader.Read(tableFilePath);
            foreach (var row in table.Rows)
            {
                if (string.Equals(row.Code, code, StringComparison.Ordinal) && row.Description.Length > 0)
                    return $"{code} {row.Description}";
            }
        }
        catch (Exception)
        {
            // The name falls back to the bare code; opening still works for a hand-made schedule.
        }

        return code;
    }
}
