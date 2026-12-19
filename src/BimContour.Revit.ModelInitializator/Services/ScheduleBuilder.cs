using System;
using System.Linq;
using Autodesk.Revit.DB;
using CoreDefs = BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Builds a <see cref="ViewSchedule" /> from a portable <see cref="CoreDefs.ScheduleDefinition" />.
/// </summary>
public sealed class ScheduleBuilder
{
    private readonly PortableKeyResolver _resolver;

    public ScheduleBuilder(PortableKeyResolver resolver)
    {
        _resolver = resolver;
    }

    /// <summary>
    ///     Creates the schedule and applies its fields, filters, sorting and view template.
    /// </summary>
    public ViewSchedule Build(Document document, CoreDefs.ScheduleDefinition definition, string name)
    {
        var schedule = ViewSchedule.CreateSchedule(document, _resolver.CategoryId(definition.Category));
        schedule.Name = name;

        var scheduleDefinition = schedule.Definition;
        var schedulableFields = scheduleDefinition.GetSchedulableFields();

        foreach (var field in definition.Fields)
        {
            var schedulable = schedulableFields.FirstOrDefault(candidate => candidate.GetName(document) == field.Name);
            if (schedulable is null) continue;
            if (schedulable.IsValidObject)
                scheduleDefinition.AddField(schedulable);
        }

        foreach (var filter in definition.Filters)
        {
            var fieldId = FieldId(scheduleDefinition, filter.Field);
            if (fieldId == ScheduleFieldId.InvalidScheduleFieldId) continue;

            var type = FilterType(filter.Operator);
            var scheduleFilter = type is ScheduleFilterType.HasValue or ScheduleFilterType.HasNoValue
                ? new ScheduleFilter(fieldId, type)
                : new ScheduleFilter(fieldId, type, filter.Value);

            scheduleDefinition.AddFilter(scheduleFilter);
        }

        foreach (var group in definition.SortGroup)
        {
            var fieldId = FieldId(scheduleDefinition, group.Field);
            if (fieldId == ScheduleFieldId.InvalidScheduleFieldId) continue;

            var sort = new ScheduleSortGroupField(
                fieldId,
                group.Ascending ? ScheduleSortOrder.Ascending : ScheduleSortOrder.Descending);
            sort.ShowHeader = group.Group;
            sort.ShowFooter = group.Group;
            scheduleDefinition.AddSortGroupField(sort);
        }

        if (!string.IsNullOrEmpty(definition.ViewTemplate))
        {
            var templateId = _resolver.ViewTemplateId(document, definition.ViewTemplate);
            if (templateId != ElementId.InvalidElementId)
                schedule.ViewTemplateId = templateId;
        }

        return schedule;
    }

    private static ScheduleFieldId FieldId(ScheduleDefinition definition, string name)
    {
        for (var i = 0; i < definition.GetFieldCount(); i++)
        {
            if (definition.GetField(i).GetName() == name)
                return definition.GetField(i).FieldId;
        }

        return ScheduleFieldId.InvalidScheduleFieldId;
    }

    private static ScheduleFilterType FilterType(CoreDefs.FilterOperator op)
    {
        return (ScheduleFilterType)Enum.Parse(typeof(ScheduleFilterType), op.ToString(), true);
    }
}
