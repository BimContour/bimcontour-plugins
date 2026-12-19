using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BimContour.Revit.CodeSchedules.Core.SemanticModel;

namespace BimContour.Revit.CodeSchedules.Core.Tests;

/// <summary>
///     Reads the report semantic model (bimcontour/report-model v1): positions, classification rules
///     of all three methods, parameter lists and the non-blocking validation warnings.
/// </summary>
public sealed class ReportModelReaderTests
{
    private readonly ReportModelReader _reader = new();

    [Test]
    public async Task Parse_ReadsReportAndPositions()
    {
        var model = _reader.Parse(ModelJson);

        await Assert.That(model.ReportId).IsEqualTo(1);
        await Assert.That(model.ReportName).IsEqualTo("Бюджетный отчёт");
        await Assert.That(model.Positions).Count().IsEqualTo(3);
        await Assert.That(model.EnabledPositions).Count().IsEqualTo(2);
        await Assert.That(model.GeneratedAt).IsNotNull();
        await Assert.That(model.Notes.Count).IsEqualTo(1);
        await Assert.That(model.ClassificationParameterNames[0]).IsEqualTo("Описание по классификатору");
    }

    [Test]
    public async Task Parse_ClassifierDescriptionRule_HasValuesAndTypeField()
    {
        var position = _reader.Parse(ModelJson).FindPosition("1.1.1.1.0")!;

        await Assert.That(position).IsNotNull();
        await Assert.That(position.Classification.Method).IsEqualTo(ClassificationMethod.ClassifierDescription);
        await Assert.That(position.Classification.Parameter).IsEqualTo("Описание по классификатору");
        await Assert.That(position.Classification.Values[0]).IsEqualTo("Разрабатываемый грунт");
        await Assert.That(position.Classification.Field!.Kind).IsEqualTo(FieldReferenceKind.TypeParameter);
        await Assert.That(position.Classification.Field!.ParameterName).IsEqualTo("Описание по классификатору");

        var condition = position.Classification.AllConditions.Single();
        await Assert.That(condition.Operator).IsEqualTo(ComparisonOperator.Equals);
        await Assert.That(condition.Value.Text).IsEqualTo("Разрабатываемый грунт");
        await Assert.That(position.Classification.IsEmptyRule).IsFalse();
    }

    [Test]
    public async Task Parse_CategoryRule_KeepsCategoriesAndNumberValue()
    {
        var position = _reader.Parse(ModelJson).FindPosition("5.1.1.1.0")!;

        await Assert.That(position.Classification.Method).IsEqualTo(ClassificationMethod.Category);
        await Assert.That(position.Classification.Categories[0]).IsEqualTo("Помещения");
        await Assert.That(position.Classification.Note).IsNotNull();

        var leaves = position.Classification.AllConditions.ToList();
        await Assert.That(leaves).Count().IsEqualTo(3);
        var underground = leaves.Single(condition => condition.RawField.Contains("Подземная", StringComparison.Ordinal));
        await Assert.That(underground.Value.Kind).IsEqualTo(ConditionValueKind.Number);
        await Assert.That(underground.Value.Number).IsEqualTo(1d);
    }

    [Test]
    public async Task Parse_PropertiesRule_PreservesOrTree()
    {
        var position = _reader.Parse(ModelJson).FindPosition("3.7.1.1.0")!;

        await Assert.That(position.Classification.Method).IsEqualTo(ClassificationMethod.Properties);
        await Assert.That(position.Classification.Conditions!.Kind).IsEqualTo(ConditionNodeKind.Or);
        await Assert.That(position.Classification.Conditions!.Children).Count().IsEqualTo(2);

        var leaves = position.Classification.AllConditions.ToList();
        await Assert.That(leaves).Count().IsEqualTo(2);
        var name = leaves.Single(condition => condition.Field.Kind == FieldReferenceKind.ElementName);
        await Assert.That(name.Operator).IsEqualTo(ComparisonOperator.Contains);
        await Assert.That(name.Value.Text).IsEqualTo("Внутренняя пожарная отсечка");
    }

    [Test]
    public async Task Parse_ParametersKeepColumnOrder()
    {
        var position = _reader.Parse(ModelJson).FindPosition("1.1.1.1.0")!;

        await Assert.That(position.Parameters.Required).Count().IsEqualTo(3);
        await Assert.That(position.Parameters.Columns[0]).IsEqualTo("Demo_Описание");
        await Assert.That(position.Parameters.Columns[1]).IsEqualTo("Объем");
        await Assert.That(position.Parameters.EffectiveColumns).Count().IsEqualTo(3);
        await Assert.That(position.Parameters.IsRequired("Площадь")).IsTrue();
        await Assert.That(position.Parameters.Calculation[0]).IsEqualTo("Объем");
    }

    [Test]
    public async Task Parse_EmptyRule_IsReportedAndNotTreatedAsMatchAll()
    {
        var model = _reader.Parse(ModelWithClassification("""
            "method": "properties",
            "conditions": { "op": "and", "children": [] }
            """));

        var position = model.Positions.Single();
        await Assert.That(position.Classification.IsEmptyRule).IsTrue();
        await Assert.That(model.Warnings.Any(warning => warning.Contains("пустое правило", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Parse_ClassifierDescriptionWithoutTree_BuildsImpliedRule()
    {
        var model = _reader.Parse(ModelWithClassification("""
            "method": "classifierDescription",
            "parameter": "Описание по классификатору",
            "values": ["Разрабатываемый грунт", "Форшахта"]
            """));

        var classification = model.Positions.Single().Classification;
        var condition = classification.AllConditions.Single();
        await Assert.That(condition.Operator).IsEqualTo(ComparisonOperator.In);
        await Assert.That(condition.Value.Kind).IsEqualTo(ConditionValueKind.Array);
        await Assert.That(condition.Field.Kind).IsEqualTo(FieldReferenceKind.TypeParameter);
    }

    [Test]
    public async Task Parse_CategoryWithoutTree_BuildsImpliedRule()
    {
        var model = _reader.Parse(ModelWithClassification("""
            "method": "category",
            "categories": ["Помещения"]
            """));

        var classification = model.Positions.Single().Classification;
        var condition = classification.AllConditions.Single();
        await Assert.That(condition.Field.Kind).IsEqualTo(FieldReferenceKind.Category);
        await Assert.That(condition.Value.Text).IsEqualTo("Помещения");
    }

    [Test]
    public async Task Parse_UnknownFieldAndOperator_AreWarnings()
    {
        var model = _reader.Parse(ModelWithClassification("""
            "method": "properties",
            "conditions": {
              "op": "and",
              "children": [
                { "field": "Pars.Профиль.Pars.Demo_Периметр", "operator": "like_unknown", "value": "x" }
              ]
            }
            """));

        await Assert.That(model.Warnings.Any(warning => warning.Contains("неизвестное поле", StringComparison.Ordinal))).IsTrue();
        await Assert.That(model.Warnings.Any(warning => warning.Contains("неизвестный оператор", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Parse_DuplicateCode_IsWarned()
    {
        var model = _reader.Parse(ModelWithPositions(
            Position("1.1.1.1.0", enabled: true),
            Position("1.1.1.1.0", enabled: true)));

        await Assert.That(model.Warnings.Any(warning => warning.Contains("несколько раз", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Parse_DisabledPosition_DoesNotProduceWarningsAndIsNotEnabled()
    {
        var model = _reader.Parse(ModelWithPositions(
            Position("1.1.1.1.0", enabled: true),
            Position("1.1.1.1.0-копия", enabled: false, article: "")));

        await Assert.That(model.EnabledPositions).Count().IsEqualTo(1);
        await Assert.That(model.Positions).Count().IsEqualTo(2);
        await Assert.That(model.Warnings.Any(warning => warning.Contains("название статьи", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task Parse_WrongFormat_Throws()
    {
        var json = ModelJson.Replace("bimcontour/report-model", "something/else", StringComparison.Ordinal);
        await Assert.That(() => _reader.Parse(json)).Throws<InvalidDataException>();
    }

    [Test]
    public async Task Parse_MalformedJson_Throws()
    {
        await Assert.That(() => _reader.Parse("{ not json")).Throws<InvalidDataException>();
    }

    [Test]
    public async Task Parse_EmptyText_Throws()
    {
        await Assert.That(() => _reader.Parse("   ")).Throws<ArgumentException>();
    }

    [Test]
    public async Task Read_FileWithBom_Works()
    {
        var path = Path.Combine(Path.GetTempPath(), "semantic-model-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, ModelJson, new System.Text.UTF8Encoding(true));
            var model = _reader.Read(path);
            await Assert.That(model.Positions).Count().IsEqualTo(3);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private const string ModelJson = """
        {
          "format": "bimcontour/report-model",
          "version": 1,
          "generatedAt": "2026-12-12T11:55:21.202Z",
          "report": { "id": 1, "name": "Бюджетный отчёт" },
          "summary": { "positions": 3, "enabled": 2, "parameters": 3, "classificationParameters": 1 },
          "classificationParameters": ["Описание по классификатору"],
          "parameters": ["Объем", "Площадь", "Demo_Описание"],
          "notes": ["Помещения — исключение."],
          "positions": [
            {
              "code": "1.1.1.1.0",
              "article": "0-цикл: земляные работы",
              "group": "СМР ниже нуля",
              "sheet": "general",
              "path": ["СМР ниже нуля", "0-цикл", "0-цикл", "0-цикл: земляные работы"],
              "enabled": true,
              "unit": "м3",
              "measure": "Объем",
              "formula": "[Pars.Объем]",
              "classification": {
                "method": "classifierDescription",
                "parameter": "Описание по классификатору",
                "field": "Pars.Тип.Pars['Описание по классификатору']",
                "values": ["Разрабатываемый грунт"],
                "categories": [],
                "properties": [
                  { "name": "Описание по классификатору", "field": "Pars.Тип.Pars['Описание по классификатору']", "operator": "eq", "value": "Разрабатываемый грунт" }
                ],
                "conditions": {
                  "op": "and",
                  "children": [
                    { "field": "Pars.Тип.Pars['Описание по классификатору']", "operator": "eq", "value": "Разрабатываемый грунт" }
                  ]
                }
              },
              "parameters": {
                "required": ["Объем", "Площадь", "Demo_Описание"],
                "calculation": ["Объем"],
                "columns": ["Demo_Описание", "Объем", "Площадь"],
                "formulaFields": ["Pars.Объем"]
              }
            },
            {
              "code": "5.1.1.1.0",
              "article": "отделка полов паркинга",
              "group": "Внутренняя отделка ниже нуля",
              "sheet": "general",
              "path": ["Внутренняя отделка ниже нуля", "Паркинг", "Паркинг", "отделка полов паркинга"],
              "enabled": true,
              "unit": "м2",
              "measure": "Площадь",
              "formula": "[Pars.Площадь]",
              "classification": {
                "method": "category",
                "parameter": null,
                "field": null,
                "values": [],
                "categories": ["Помещения"],
                "properties": [
                  { "name": "Категория Revit", "field": "Category", "operator": "eq", "value": "Помещения" },
                  { "name": "Demo_Подземная часть (0 или 1)", "field": "Pars['Demo_Подземная часть (0 или 1)']", "operator": "eq", "value": 1 },
                  { "name": "Demo_Назначение", "field": "Pars.Demo_Назначение", "operator": "eq", "value": "Паркинг" }
                ],
                "conditions": {
                  "op": "and",
                  "children": [
                    { "field": "Category", "operator": "eq", "value": "Помещения" },
                    { "field": "Pars['Demo_Подземная часть (0 или 1)']", "operator": "eq", "value": 1 },
                    { "field": "Pars.Demo_Назначение", "operator": "eq", "value": "Паркинг" }
                  ]
                },
                "note": "У помещений нет типа."
              },
              "parameters": {
                "required": ["Площадь", "Demo_Описание"],
                "calculation": ["Площадь"],
                "columns": ["Demo_Описание", "Площадь"],
                "formulaFields": ["Pars.Площадь"]
              }
            },
            {
              "code": "3.7.1.1.0",
              "article": "внутренняя отсечка",
              "group": "Фасад",
              "sheet": "general",
              "path": ["Фасад", "Монтаж отсечек", "Монтаж отсечек", "внутренняя отсечка"],
              "enabled": false,
              "unit": "м пог",
              "measure": "Длина",
              "formula": "[Pars.Длина] / 1000",
              "classification": {
                "method": "properties",
                "parameter": null,
                "field": null,
                "values": [],
                "categories": [],
                "properties": [
                  { "name": "Demo_Описание", "field": "Pars.Demo_Описание", "operator": "eq", "value": "Внутренняя отсечка" },
                  { "name": "Имя", "field": "Name", "operator": "contains", "value": "Внутренняя пожарная отсечка" }
                ],
                "conditions": {
                  "op": "or",
                  "children": [
                    { "op": "and", "children": [ { "field": "Pars.Demo_Описание", "operator": "eq", "value": "Внутренняя отсечка" } ] },
                    { "op": "and", "children": [ { "field": "Name", "operator": "contains", "value": "Внутренняя пожарная отсечка" } ] }
                  ]
                }
              },
              "parameters": {
                "required": ["Длина", "Demo_Описание"],
                "calculation": ["Длина"],
                "columns": ["Demo_Описание", "Длина"],
                "formulaFields": ["Pars.Длина"]
              }
            }
          ]
        }
        """;

    private static string ModelWithClassification(string classification)
    {
        return $$"""
            {
              "format": "bimcontour/report-model",
              "version": 1,
              "report": { "id": 1, "name": "Тест" },
              "positions": [
                {
                  "code": "1.1.1.1.0",
                  "article": "Тестовая статья",
                  "group": "Группа",
                  "sheet": "general",
                  "path": ["Группа", "Тестовая статья"],
                  "enabled": true,
                  "unit": "шт",
                  "measure": "Количество",
                  "formula": "1",
                  "classification": { {{classification}} },
                  "parameters": {
                    "required": ["Demo_Описание"],
                    "calculation": [],
                    "columns": ["Demo_Описание"],
                    "formulaFields": []
                  }
                }
              ]
            }
            """;
    }

    private static string ModelWithPositions(params string[] positions)
    {
        return $$"""
            {
              "format": "bimcontour/report-model",
              "version": 1,
              "report": { "id": 1, "name": "Тест" },
              "positions": [ {{string.Join(",", positions)}} ]
            }
            """;
    }

    private static string Position(string code, bool enabled, string article = "Статья")
    {
        return $$"""
            {
              "code": "{{code}}",
              "article": "{{article}}",
              "group": "Группа",
              "sheet": "general",
              "path": ["Группа", "{{article}}"],
              "enabled": {{enabled.ToString().ToLowerInvariant()}},
              "unit": "шт",
              "measure": "Количество",
              "formula": "1",
              "classification": {
                "method": "properties",
                "conditions": {
                  "op": "and",
                  "children": [ { "field": "Pars.Demo_Описание", "operator": "eq", "value": "x" } ]
                }
              },
              "parameters": { "required": ["Demo_Описание"], "calculation": [], "columns": ["Demo_Описание"], "formulaFields": [] }
            }
            """;
    }
}
