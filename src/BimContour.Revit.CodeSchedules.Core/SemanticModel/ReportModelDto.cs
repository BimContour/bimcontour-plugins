using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

// The JSON shape of «Семантическая модель отчёта» (format bimcontour/report-model v1). The DTOs are
// internal to the reader: the plugin consumes the domain model, and an unknown future field is
// ignored instead of breaking deserialization.
internal sealed class ReportModelDto
{
    [JsonPropertyName("format")] public string? Format { get; set; }
    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("generatedAt")] public DateTimeOffset? GeneratedAt { get; set; }
    [JsonPropertyName("report")] public ReportDto? Report { get; set; }
    [JsonPropertyName("classificationParameters")] public List<string>? ClassificationParameters { get; set; }
    [JsonPropertyName("parameters")] public List<string>? Parameters { get; set; }
    [JsonPropertyName("notes")] public List<string>? Notes { get; set; }
    [JsonPropertyName("positions")] public List<PositionDto>? Positions { get; set; }
}

internal sealed class ReportDto
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
}

internal sealed class PositionDto
{
    [JsonPropertyName("code")] public string? Code { get; set; }
    [JsonPropertyName("article")] public string? Article { get; set; }
    [JsonPropertyName("group")] public string? Group { get; set; }
    [JsonPropertyName("sheet")] public string? Sheet { get; set; }
    [JsonPropertyName("path")] public List<string>? Path { get; set; }
    [JsonPropertyName("enabled")] public bool? Enabled { get; set; }
    [JsonPropertyName("unit")] public string? Unit { get; set; }
    [JsonPropertyName("measure")] public string? Measure { get; set; }
    [JsonPropertyName("formula")] public string? Formula { get; set; }
    [JsonPropertyName("classification")] public ClassificationDto? Classification { get; set; }
    [JsonPropertyName("parameters")] public ParametersDto? Parameters { get; set; }
}

internal sealed class ClassificationDto
{
    [JsonPropertyName("method")] public string? Method { get; set; }
    [JsonPropertyName("parameter")] public string? Parameter { get; set; }
    [JsonPropertyName("field")] public string? Field { get; set; }
    [JsonPropertyName("values")] public List<string>? Values { get; set; }
    [JsonPropertyName("categories")] public List<string>? Categories { get; set; }
    [JsonPropertyName("properties")] public List<PropertyDto>? Properties { get; set; }
    [JsonPropertyName("conditions")] public ConditionDto? Conditions { get; set; }
    [JsonPropertyName("note")] public string? Note { get; set; }
}

internal sealed class PropertyDto
{
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("field")] public string? Field { get; set; }
    [JsonPropertyName("operator")] public string? Operator { get; set; }
    [JsonPropertyName("value")] public JsonElement? Value { get; set; }
}

internal sealed class ConditionDto
{
    [JsonPropertyName("op")] public string? Op { get; set; }
    [JsonPropertyName("children")] public List<ConditionDto>? Children { get; set; }
    [JsonPropertyName("field")] public string? Field { get; set; }
    [JsonPropertyName("operator")] public string? Operator { get; set; }
    [JsonPropertyName("value")] public JsonElement? Value { get; set; }
}

internal sealed class ParametersDto
{
    [JsonPropertyName("required")] public List<string>? Required { get; set; }
    [JsonPropertyName("calculation")] public List<string>? Calculation { get; set; }
    [JsonPropertyName("columns")] public List<string>? Columns { get; set; }
    [JsonPropertyName("formulaFields")] public List<string>? FormulaFields { get; set; }
}
