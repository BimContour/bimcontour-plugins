using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.CodeSchedules.Services;

public sealed partial class ScheduleCreatorService
{
    /// <summary>
    ///     The combined «Семейство и типоразмер» field of a category schedule: Revit offers it when
    ///     it exposes the combined parameter to the category's schedule.
    /// </summary>
    private const string FamilyAndTypeFieldName = "Семейство и типоразмер";

    /// <summary>
    ///     Adds the columns every code schedule starts with: family, type and count. The names are
    ///     recorded so a matching checkbox from the table does not add the field twice.
    /// </summary>
    private static void AddRequiredFields(
        Document document,
        ScheduleDefinition definition,
        IList<SchedulableField> schedulableFields,
        ISet<string> addedNames,
        List<string> missingFields)
    {
        AddRequiredParameterField(document, definition, schedulableFields,
            BuiltInParameter.ELEM_FAMILY_PARAM, "Семейство", addedNames, missingFields);
        AddRequiredParameterField(document, definition, schedulableFields,
            BuiltInParameter.ELEM_TYPE_PARAM, "Типоразмер", addedNames, missingFields);
        AddCountField(definition, addedNames, missingFields);
    }

    /// <summary>
    ///     Adds the columns every category schedule starts with: the classifier code, the combined
    ///     «Семейство и типоразмер» field and count. When Revit does not offer the combined field for
    ///     the category, the separate family and type fields stand in for it.
    /// </summary>
    private static void AddCategoryRequiredFields(
        Document document,
        ScheduleDefinition definition,
        IList<SchedulableField> schedulableFields,
        ISet<string> addedNames,
        List<string> missingFields,
        string codeParameterName)
    {
        AddNamedField(document, definition, schedulableFields, codeParameterName, addedNames, missingFields);

        if (!AddCombinedFamilyAndTypeField(document, definition, schedulableFields, addedNames))
        {
            var familyAdded = AddRequiredParameterField(document, definition, schedulableFields,
                BuiltInParameter.ELEM_FAMILY_PARAM, "Семейство", addedNames, missingFields);
            var typeAdded = AddRequiredParameterField(document, definition, schedulableFields,
                BuiltInParameter.ELEM_TYPE_PARAM, "Типоразмер", addedNames, missingFields);
            if (!familyAdded && !typeAdded)
            {
                // The combined field is the single user-facing field of the category schedule: the
                // separate names are only its fallback, so one note replaces the three.
                RemoveMissing(missingFields, "Семейство");
                RemoveMissing(missingFields, "Типоразмер");
                AddMissing(missingFields, FamilyAndTypeFieldName);
            }
        }

        AddCountField(definition, addedNames, missingFields);
    }

    /// <summary>
    ///     Adds the field of the built-in parameter. Returns <see langword="false" /> and records the
    ///     field name as missing when the definition does not expose it.
    /// </summary>
    private static bool AddRequiredParameterField(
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
            return false;
        }

        definition.AddField(schedulable);
        addedNames.Add(name);
        addedNames.Add(schedulable.GetName(document));
        return true;
    }

    /// <summary>
    ///     Adds the field with the given parameter name. Returns <see langword="false" /> and records
    ///     the name as missing when the definition has no such field.
    /// </summary>
    private static bool AddNamedField(
        Document document,
        ScheduleDefinition definition,
        IList<SchedulableField> schedulableFields,
        string name,
        ISet<string> addedNames,
        List<string> missingFields)
    {
        if (addedNames.Contains(name)) return true;

        if (!TryAddField(document, definition, schedulableFields, name))
        {
            AddMissing(missingFields, name);
            return false;
        }

        addedNames.Add(name);
        return true;
    }

    /// <summary>
    ///     Adds the combined «Семейство и типоразмер» field. Returns <see langword="false" /> when the
    ///     definition does not expose it for the category.
    /// </summary>
    private static bool AddCombinedFamilyAndTypeField(
        Document document,
        ScheduleDefinition definition,
        IList<SchedulableField> schedulableFields,
        ISet<string> addedNames)
    {
        var schedulable = schedulableFields.FirstOrDefault(candidate =>
            candidate.ParameterId.IsParameter(BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM));
        if (schedulable is null || !schedulable.IsValidObject) return false;

        definition.AddField(schedulable);
        addedNames.Add(FamilyAndTypeFieldName);
        addedNames.Add(schedulable.GetName(document));
        return true;
    }

    private static void AddCountField(
        ScheduleDefinition definition,
        ISet<string> addedNames,
        List<string> missingFields)
    {
        try
        {
            var countField = definition.AddField(ScheduleFieldType.Count);
            addedNames.Add("Число");
            addedNames.Add(countField.GetName());
        }
        catch (Exception)
        {
            // The count field is available in normal schedules; a schedule type that refuses it
            // must not fail the whole position.
            AddMissing(missingFields, "Число");
        }
    }

    /// <summary>
    ///     Records an unavailable field once: the required fields and the table checkboxes can
    ///     both miss on the same name.
    /// </summary>
    private static void AddMissing(List<string> missingFields, string name)
    {
        if (missingFields.Any(existing => string.Equals(existing, name, StringComparison.OrdinalIgnoreCase)))
            return;

        missingFields.Add(name);
    }

    /// <summary>
    ///     Removes a field recorded as missing: its fallback was unavailable too, and the note names
    ///     the combined field instead.
    /// </summary>
    private static void RemoveMissing(List<string> missingFields, string name)
        => missingFields.RemoveAll(existing => string.Equals(existing, name, StringComparison.OrdinalIgnoreCase));
}
