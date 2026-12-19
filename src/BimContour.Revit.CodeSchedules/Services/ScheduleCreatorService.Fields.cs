using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     The field half of <see cref="ScheduleCreatorService" />: resolving the parameter names of the
///     classifier table into schedulable fields and adding them to a schedule definition.
/// </summary>
public sealed partial class ScheduleCreatorService
{
    /// <summary>
    ///     The English names of the computed fields, so a Russian table matches schedulable fields
    ///     of a non-Russian Revit session too. Shared parameters keep one name in any language.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> FieldNameAliases =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Объем"] = "Volume",
            ["Площадь"] = "Area",
            ["Длина"] = "Length",
            ["Высота"] = "Height"
        };

    /// <summary>
    ///     Adds every named field the definition offers, skipping the names the mandatory fields
    ///     already added and recording the rest as unavailable.
    /// </summary>
    private static void AddParameterFields(
        Document document,
        ScheduleDefinition definition,
        IList<SchedulableField> schedulableFields,
        IEnumerable<string> fieldNames,
        ISet<string> addedNames,
        List<string> missingFields)
    {
        foreach (var fieldName in fieldNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (addedNames.Contains(fieldName)) continue;

            if (!TryAddField(document, definition, schedulableFields, fieldName))
            {
                AddMissing(missingFields, fieldName);
                continue;
            }

            addedNames.Add(fieldName);
        }
    }

    /// <summary>
    ///     Adds one parameter field by name. Computed fields match through their English alias, so a
    ///     Russian table works in an English Revit session too. Returns <see langword="false" /> when
    ///     the definition has no such field.
    /// </summary>
    private static bool TryAddField(
        Document document,
        ScheduleDefinition definition,
        IList<SchedulableField> schedulableFields,
        string fieldName)
    {
        var schedulable = FindSchedulableField(document, schedulableFields, fieldName);
        if (schedulable is null || !schedulable.IsValidObject) return false;

        definition.AddField(schedulable);
        return true;
    }

    private static SchedulableField? FindSchedulableField(
        Document document,
        IList<SchedulableField> schedulableFields,
        string fieldName)
        => schedulableFields.FirstOrDefault(candidate =>
        {
            var candidateName = candidate.GetName(document);
            if (string.Equals(candidateName, fieldName, StringComparison.OrdinalIgnoreCase)) return true;
            return FieldNameAliases.TryGetValue(fieldName, out var alias)
                && string.Equals(candidateName, alias, StringComparison.OrdinalIgnoreCase);
        });

    private static ScheduleFieldId FieldId(ScheduleDefinition definition, string name)
    {
        for (var index = 0; index < definition.GetFieldCount(); index++)
        {
            if (string.Equals(definition.GetField(index).GetName(), name, StringComparison.OrdinalIgnoreCase))
                return definition.GetField(index).FieldId;
        }

        return ScheduleFieldId.InvalidScheduleFieldId;
    }
}
