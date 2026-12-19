using System;
using System.Linq;
using System.Text.Json;
using BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Core.Serialization;

/// <summary>
///     Reads legacy JSON template files. Built-in and shared parameters are stored as portable
///     <c>BUILTIN:</c>/<c>SHARED:</c> references, never as element ids. Templates are no longer written
///     as JSON — the write path was removed once native <c>.rvt</c> templates replaced it.
/// </summary>
public sealed class TemplateSerializer
{
    private const string ScheduleType = "schedule";
    private const string ViewType = "view";

    private readonly JsonSerializerOptions _options;

    public TemplateSerializer()
    {
        _options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        };
    }

    /// <summary>
    ///     Deserializes the template from JSON. Throws <see cref="FormatException" /> on a malformed or
    ///     unrecognized payload.
    /// </summary>
    public ModelTemplate Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("JSON is required", nameof(json));

        string type;
        using (var document = JsonDocument.Parse(json))
        {
            type = document.RootElement.GetProperty("type").GetString() ?? string.Empty;
        }

        return type switch
        {
            ScheduleType => new ModelTemplate(ToSchedule(Require(JsonSerializer.Deserialize<ScheduleTemplateDto>(json, _options)))),
            ViewType => new ModelTemplate(ToView(Require(JsonSerializer.Deserialize<ViewTemplateDto>(json, _options)))),
            _ => throw new FormatException($"Unrecognized template type: '{type}'")
        };
    }

    private static ScheduleDefinition ToSchedule(ScheduleTemplateDto dto)
    {
        return new ScheduleDefinition(
            dto.Name,
            dto.Category,
            dto.ViewTemplate,
            dto.Fields.Select(field => new ScheduleField(field.Name, ParseParameter(field.Parameter))).ToList(),
            dto.Filters.Select(filter => new ScheduleFilter(filter.Field, ParseOperator(filter.Operator), filter.Value)).ToList(),
            dto.SortGroup.Select(group => new SortGroupField(group.Field, group.Ascending, group.Group)).ToList());
    }

    private static ViewDefinition ToView(ViewTemplateDto dto)
    {
        return new ViewDefinition(
            dto.Name,
            ParseViewKind(dto.ViewType),
            dto.Category,
            dto.Level,
            dto.ViewTemplate,
            dto.Scale ?? 0,
            dto.Discipline,
            dto.Filters.Select(filter => new ViewFilter(filter.Name)).ToList(),
            dto.CategoryVisibility.Select(visibility => new CategoryVisibility(visibility.Category, visibility.Hidden)).ToList());
    }

    private static ParameterKey ParseParameter(string value)
    {
        const string builtIn = "BUILTIN:";
        const string shared = "SHARED:";

        if (value.StartsWith(builtIn, StringComparison.OrdinalIgnoreCase))
            return new ParameterKey(ParameterKind.BuiltIn, value.Substring(builtIn.Length));
        if (value.StartsWith(shared, StringComparison.OrdinalIgnoreCase))
            return new ParameterKey(ParameterKind.Shared, value.Substring(shared.Length));

        throw new FormatException($"Unrecognized parameter reference: '{value}'");
    }

    private static FilterOperator ParseOperator(string value)
    {
        if (Enum.TryParse(value, true, out FilterOperator result)) return result;
        throw new FormatException($"Unrecognized filter operator: '{value}'");
    }

    private static ViewKind ParseViewKind(string value)
    {
        if (Enum.TryParse(value, true, out ViewKind result)) return result;
        throw new FormatException($"Unrecognized view type: '{value}'");
    }

    private static T Require<T>(T? value)
    {
        return value ?? throw new FormatException("Template payload is empty");
    }
}
