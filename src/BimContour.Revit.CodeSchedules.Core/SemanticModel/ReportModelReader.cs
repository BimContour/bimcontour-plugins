using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

/// <summary>
///     Reads the semantic model of a report («Семантическая модель отчёта — … .json», format
///     <c>bimcontour/report-model</c> v1) exported by a BI tool. The reader validates the format and
///     the position rules and returns a domain model plus non-blocking warnings: an unknown field
///     or an empty rule affects one position, never the whole model.
/// </summary>
public sealed class ReportModelReader
{
    /// <summary>The expected value of the document's <c>format</c> property.</summary>
    public const string ExpectedFormat = "bimcontour/report-model";

    /// <summary>The schema version this reader understands.</summary>
    public const int SupportedVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    private readonly ReportModelValidator _validator = new();

    /// <summary>
    ///     Reads the model from a JSON file. Shared read access keeps the file readable while it is
    ///     open in a browser; the file is never locked by the plugin.
    /// </summary>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    /// <exception cref="InvalidDataException">The file is not a valid report model.</exception>
    public ReportModel Read(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Путь к файлу семантической модели не задан.", nameof(filePath));

        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream, Encoding.UTF8, true);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>
    ///     Parses the model from JSON text.
    /// </summary>
    /// <exception cref="ArgumentException">The text is empty.</exception>
    /// <exception cref="InvalidDataException">The text is not a valid report model.</exception>
    public ReportModel Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new ArgumentException("Текст семантической модели пуст.", nameof(json));

        ReportModelDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<ReportModelDto>(json, Options);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                "Файл не является семантической моделью отчёта: некорректный JSON.", exception);
        }

        if (dto is null)
            throw new InvalidDataException("Файл не является семантической моделью отчёта: пустой объект.");

        if (!string.Equals(dto.Format, ExpectedFormat, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"Файл не является семантической моделью отчёта: ожидается формат «{ExpectedFormat}», " +
                $"найден «{dto.Format ?? "не указан"}».");
        }

        var warnings = new List<string>();
        if (dto.Version > SupportedVersion)
        {
            warnings.Add(
                $"Версия схемы {dto.Version} новее поддерживаемой {SupportedVersion}: неизвестные поля пропущены.");
        }

        var positions = new List<ReportPosition>();
        foreach (var positionDto in dto.Positions ?? new List<PositionDto>())
        {
            var position = MapPosition(positionDto, warnings);
            if (position is not null) positions.Add(position);
        }

        warnings.AddRange(_validator.Validate(positions));

        return new ReportModel(
            dto.Report?.Id ?? 0,
            dto.Report?.Name ?? string.Empty,
            dto.GeneratedAt,
            positions,
            CleanNames(dto.Parameters),
            CleanNames(dto.ClassificationParameters),
            CleanNames(dto.Notes),
            warnings);
    }

    private static ReportPosition? MapPosition(PositionDto dto, ICollection<string> warnings)
    {
        var code = (dto.Code ?? string.Empty).Trim();
        var article = (dto.Article ?? string.Empty).Trim();
        if (code.Length == 0 && article.Length == 0)
        {
            warnings.Add("Позиция без кода и названия статьи пропущена.");
            return null;
        }

        var group = (dto.Group ?? string.Empty).Trim();
        var sheet = (dto.Sheet ?? string.Empty).Trim();
        var path = CleanNames(dto.Path);
        if (path.Count == 0)
        {
            path = new[] { group, article }
                .Where(part => part.Length > 0)
                .ToList();
        }

        var label = code.Length > 0 ? code : "«" + article + "»";
        var classification = MapClassification(dto.Classification, label, warnings);
        var parameters = MapParameters(dto.Parameters);

        return new ReportPosition(
            code,
            article,
            group,
            sheet,
            path,
            dto.Enabled ?? true,
            (dto.Unit ?? string.Empty).Trim(),
            (dto.Measure ?? string.Empty).Trim(),
            (dto.Formula ?? string.Empty).Trim(),
            classification,
            parameters);
    }

    private static PositionClassification MapClassification(
        ClassificationDto? dto,
        string label,
        ICollection<string> warnings)
    {
        if (dto is null)
        {
            warnings.Add($"Позиция {label}: в модели нет правила классификации.");
            return new PositionClassification(
                ClassificationMethod.Unknown, null, null, null, null, null, null, null);
        }

        var method = ClassificationMethods.Parse(dto.Method);
        if (method == ClassificationMethod.Unknown)
            warnings.Add($"Позиция {label}: неизвестный способ классификации «{dto.Method ?? "не указан"}».");

        var values = CleanNames(dto.Values);
        var categories = CleanNames(dto.Categories);
        var properties = (dto.Properties ?? new List<PropertyDto>())
            .Select(MapProperty)
            .Where(condition => condition is not null)
            .Cast<ClassificationCondition>()
            .ToList();

        var conditions = MapConditions(dto.Conditions);
        if ((conditions is null || !conditions.HasLeaves) && properties.Count > 0)
            conditions = ConditionNode.And(properties.Select(ConditionNode.Leaf).ToList());

        var parameter = string.IsNullOrWhiteSpace(dto.Parameter) ? null : dto.Parameter!.Trim();
        var field = string.IsNullOrWhiteSpace(dto.Field)
            ? null
            : FieldReference.Parse(dto.Field!);

        // Older exports can carry only the method's parameter/values/categories. Build the rule the
        // method implies so the position is still classifiable instead of silently matching nothing.
        if (conditions is null || !conditions.HasLeaves)
        {
            var implied = BuildImpliedConditions(method, parameter, field, values, categories);
            if (implied is not null) conditions = implied;
        }

        if (method == ClassificationMethod.ClassifierDescription && field is null && parameter is not null)
            field = FieldReference.Parse("Pars.Тип.Pars['" + parameter + "']");

        return new PositionClassification(
            method,
            parameter,
            field,
            values,
            categories,
            properties,
            conditions,
            string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note!.Trim());
    }

    private static ConditionNode? BuildImpliedConditions(
        ClassificationMethod method,
        string? parameter,
        FieldReference? field,
        IReadOnlyList<string> values,
        IReadOnlyList<string> categories)
    {
        switch (method)
        {
            case ClassificationMethod.ClassifierDescription:
                {
                    var parameterField = field
                        ?? (parameter is null ? null : FieldReference.Parse("Pars.Тип.Pars['" + parameter + "']"));
                    if (parameterField is null || values.Count == 0) return null;

                    var condition = new ClassificationCondition(
                        parameterField.Raw,
                        parameterField,
                        values.Count == 1 ? ComparisonOperator.Equals : ComparisonOperator.In,
                        values.Count == 1 ? ConditionValue.FromString(values[0]) : ConditionValue.FromStrings(values));
                    return ConditionNode.Leaf(condition);
                }

            case ClassificationMethod.Category:
                {
                    if (categories.Count == 0) return null;

                    var categoryField = FieldReference.Parse("Category");
                    var condition = new ClassificationCondition(
                        "Category",
                        categoryField,
                        categories.Count == 1 ? ComparisonOperator.Equals : ComparisonOperator.In,
                        categories.Count == 1
                            ? ConditionValue.FromString(categories[0])
                            : ConditionValue.FromStrings(categories));
                    return ConditionNode.Leaf(condition);
                }

            default:
                return null;
        }
    }

    private static ConditionNode? MapConditions(ConditionDto? dto)
    {
        if (dto is null) return null;

        var operation = (dto.Op ?? string.Empty).Trim().ToLowerInvariant();
        if (operation is "and" or "or")
        {
            var children = (dto.Children ?? new List<ConditionDto>())
                .Select(MapConditions)
                .Where(node => node is not null)
                .Cast<ConditionNode>()
                .ToList();

            return operation == "and" ? ConditionNode.And(children) : ConditionNode.Or(children);
        }

        var rawField = (dto.Field ?? string.Empty).Trim();
        var value = dto.Value.HasValue ? ConditionValue.FromJson(dto.Value.Value) : ConditionValue.None;
        var condition = new ClassificationCondition(
            rawField,
            FieldReference.Parse(rawField),
            ComparisonOperators.Parse(dto.Operator),
            value);
        return ConditionNode.Leaf(condition);
    }

    private static ClassificationCondition? MapProperty(PropertyDto dto)
    {
        var rawField = (dto.Field ?? string.Empty).Trim();
        if (rawField.Length == 0) return null;

        var value = dto.Value.HasValue ? ConditionValue.FromJson(dto.Value.Value) : ConditionValue.None;
        return new ClassificationCondition(
            rawField,
            FieldReference.Parse(rawField),
            ComparisonOperators.Parse(dto.Operator),
            value);
    }

    private static PositionParameters MapParameters(ParametersDto? dto)
    {
        return new PositionParameters(
            CleanNames(dto?.Required),
            CleanNames(dto?.Calculation),
            CleanNames(dto?.Columns),
            CleanNames(dto?.FormulaFields));
    }

    /// <summary>
    ///     Trims the names, drops empty entries and removes duplicates while preserving the export
    ///     order (specification columns are ordered by the report, so the order matters).
    /// </summary>
    private static IReadOnlyList<string> CleanNames(IEnumerable<string>? names)
    {
        if (names is null) return Array.Empty<string>();

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in names)
        {
            var name = (raw ?? string.Empty).Trim();
            if (name.Length == 0) continue;
            if (!seen.Add(name)) continue;
            result.Add(name);
        }

        return result;
    }
}
