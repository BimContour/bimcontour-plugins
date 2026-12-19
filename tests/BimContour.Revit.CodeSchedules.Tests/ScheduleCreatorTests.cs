using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.CodeSchedules.Core.Schedules;
using BimContour.Revit.CodeSchedules.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.CodeSchedules.Tests;

/// <summary>
///     Revit API tests for <see cref="ScheduleCreatorService" />: a single-category spec becomes a
///     schedule starting with the family, type and count fields, a multi-category code spec becomes
///     a multi-category schedule with the count field and any family/type fields Revit offers, an
///     existing name is skipped, and an unknown category fails the position without rolling back
///     the run.
/// </summary>
public sealed class ScheduleCreatorTests : RevitApiTest
{
    private readonly ScheduleCreatorService _creator = new(new CategoryResolver(), NullLogger<ScheduleCreatorService>.Instance);

    private Document _document = null!;

    [Before(Test)]
    public void OpenModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    [Test]
    public async Task Create_WallsSpec_ProducesScheduleWithVolumeField()
    {
        var spec = Spec("Classifier Test Стены", "05.01.02", "Объем", "Стены");

        var result = _creator.Create(_document, new[] { spec }, "Код по классификатору", "Demo_Код_по_классификатору", skipExisting: true);

        await Assert.That(result.CreatedCount).IsEqualTo(1);
        var schedule = FindSchedule(spec.Name);
        await Assert.That(schedule).IsNotNull();
        await Assert.That(schedule!.Definition.GetFieldCount()).IsPositive();
        await Assert.That(schedule.Definition.CategoryId).IsEqualTo(BuiltInCategory.OST_Walls.ToCategory(_document)!.Id);

        // The code parameter is not bound in the fixture model: the schedule is created without
        // the code filter and the outcome states it.
        var outcome = result.Outcomes.Single();
        await Assert.That(outcome.Message).Contains("без фильтра по коду");
    }

    [Test]
    public async Task Create_MultiCategoryCodeSpec_ProducesMulticategorySchedule()
    {
        var spec = Spec("Classifier Test Мульти", "05.01.02", "Demo_Описание", "Стены", "Перекрытия");

        var result = _creator.Create(_document, new[] { spec }, "Код по классификатору", "Demo_Код_по_классификатору", skipExisting: true);

        await Assert.That(result.CreatedCount).IsEqualTo(1);
        var schedule = FindSchedule(spec.Name);
        await Assert.That(schedule).IsNotNull();
        await Assert.That(schedule!.Definition.CategoryId).IsEqualTo(ElementId.InvalidElementId);

        // The multi-category path filters by the instance code parameter, not by the type
        // parameter: the outcome states the missing multi-category parameter by name.
        await Assert.That(result.Outcomes[0].Message).Contains("Demo_Код_по_классификатору");
    }

    [Test]
    public async Task Create_SingleCategory_StartsWithRequiredFieldsWithoutDuplicates()
    {
        var spec = SpecWithFields("Classifier Test Обязательные", "05.01.02", "Стены", "Семейство", "Объем");

        var result = _creator.Create(_document, new[] { spec }, "Код по классификатору", "Demo_Код_по_классификатору", skipExisting: true);

        await Assert.That(result.CreatedCount).IsEqualTo(1);
        var schedule = FindSchedule(spec.Name);
        await Assert.That(schedule).IsNotNull();
        var fields = Fields(schedule!.Definition);

        using (Assert.Multiple())
        {
            await Assert.That(fields.Count).IsGreaterThanOrEqualTo(3);
            await Assert.That(fields[0].ParameterId.IsParameter(BuiltInParameter.ELEM_FAMILY_PARAM)).IsTrue();
            await Assert.That(fields[1].ParameterId.IsParameter(BuiltInParameter.ELEM_TYPE_PARAM)).IsTrue();
            await Assert.That(fields[2].FieldType).IsEqualTo(ScheduleFieldType.Count);

            // The checked «Семейство» must not add a second family column.
            await Assert.That(fields.Count(field =>
                field.ParameterId.IsParameter(BuiltInParameter.ELEM_FAMILY_PARAM))).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Create_MultiCategory_IncludesRequiredFields()
    {
        var spec = Spec("Classifier Test Мульти Обязательные", "05.01.02", "Demo_Описание", "Стены", "Перекрытия");

        var result = _creator.Create(_document, new[] { spec }, "Код по классификатору", "Demo_Код_по_классификатору", skipExisting: true);

        await Assert.That(result.Outcomes[0].Status).IsEqualTo(ScheduleOutcomeStatus.Created);
        var schedule = FindSchedule(spec.Name);
        await Assert.That(schedule).IsNotNull();

        // Unlike a single-category schedule, a multi-category one may expose the combined
        // family-and-type field instead of separate family and type fields. The count column is
        // always added; family and type are asserted only when Revit lists them as schedulable.
        var definition = schedule!.Definition;
        var schedulableFields = definition.GetSchedulableFields();
        var familyIsSchedulable = schedulableFields.Any(candidate =>
            candidate.ParameterId.IsParameter(BuiltInParameter.ELEM_FAMILY_PARAM));
        var typeIsSchedulable = schedulableFields.Any(candidate =>
            candidate.ParameterId.IsParameter(BuiltInParameter.ELEM_TYPE_PARAM));
        var fields = Fields(definition);

        using (Assert.Multiple())
        {
            await Assert.That(fields.Count(field => field.FieldType == ScheduleFieldType.Count)).IsEqualTo(1);
            if (familyIsSchedulable)
                await Assert.That(fields.Count(field =>
                    field.ParameterId.IsParameter(BuiltInParameter.ELEM_FAMILY_PARAM))).IsEqualTo(1);
            if (typeIsSchedulable)
                await Assert.That(fields.Count(field =>
                    field.ParameterId.IsParameter(BuiltInParameter.ELEM_TYPE_PARAM))).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Create_ExistingName_IsSkipped()
    {
        var spec = Spec("Classifier Test Пропуск", "05.01.02", "Объем", "Стены");

        var first = _creator.Create(_document, new[] { spec }, "Код по классификатору", "Demo_Код_по_классификатору", skipExisting: true);
        var second = _creator.Create(_document, new[] { spec }, "Код по классификатору", "Demo_Код_по_классификатору", skipExisting: true);

        await Assert.That(first.CreatedCount).IsEqualTo(1);
        await Assert.That(second.SkippedCount).IsEqualTo(1);
        await Assert.That(second.Outcomes[0].Status).IsEqualTo(ScheduleOutcomeStatus.Skipped);
    }

    [Test]
    public async Task Create_ExistingName_WhenSkippingDisabled_GetsNumericSuffix()
    {
        var spec = Spec("Classifier Test Копия", "05.01.02", "Объем", "Стены");

        var first = _creator.Create(_document, new[] { spec }, "Код по классификатору", "Demo_Код_по_классификатору", skipExisting: true);
        var second = _creator.Create(_document, new[] { spec }, "Код по классификатору", "Demo_Код_по_классификатору", skipExisting: false);

        await Assert.That(first.CreatedCount).IsEqualTo(1);
        await Assert.That(second.CreatedCount).IsEqualTo(1);
        await Assert.That(second.Outcomes[0].Message).Contains("Classifier Test Копия (2)");
        await Assert.That(FindSchedule("Classifier Test Копия (2)")).IsNotNull();
    }

    [Test]
    public async Task Create_UnknownCategory_FailsThePositionOnly()
    {
        var failing = Spec("Classifier Test Неизвестная", "05.01.02", "Объем", "Несуществующая категория");
        var healthy = Spec("Classifier Test Здоровая", "05.01.03", "Объем", "Стены");

        var result = _creator.Create(_document, new[] { failing, healthy }, "Код по классификатору", "Demo_Код_по_классификатору", skipExisting: true);

        await Assert.That(result.FailedCount).IsEqualTo(1);
        await Assert.That(result.CreatedCount).IsEqualTo(1);
        await Assert.That(result.Outcomes[0].Message).Contains("не найдена");
        await Assert.That(FindSchedule(healthy.Name)).IsNotNull();
        await Assert.That(FindSchedule(failing.Name)).IsNull();
    }

    [Test]
    public async Task Create_NoCodeSpec_DoesNotAddFilterNote()
    {
        var spec = Spec("Classifier Test Помещения", null, "Площадь", "Помещения");

        var result = _creator.Create(_document, new[] { spec }, "Код по классификатору", "Demo_Код_по_классификатору", skipExisting: true);

        await Assert.That(result.CreatedCount).IsEqualTo(1);
        await Assert.That(result.Outcomes[0].Message).DoesNotContain("фильтр");
    }

    [Test]
    public async Task Create_VitrazhiSpecWithoutCurtainSystems_ProducesMulticategoryScheduleWithFallbackNote()
    {
        var spec = Spec("Classifier Test Витражи", "09.02.03", "Площадь", "Витражи");

        var result = _creator.Create(_document, new[] { spec }, "Код по классификатору", "Demo_Код_по_классификатору", skipExisting: true);

        await Assert.That(result.CreatedCount).IsEqualTo(1)
            .Because(result.Outcomes.Count > 0 ? result.Outcomes[0].Message : "нет результатов");
        var schedule = FindSchedule(spec.Name);
        await Assert.That(schedule).IsNotNull();

        if (Category.GetCategory(_document, BuiltInCategory.OST_Curtain_Systems) is { } systems)
        {
            // The document has curtain systems: the position resolves to its own category.
            await Assert.That(schedule!.Definition.CategoryId).IsEqualTo(systems.Id);
            return;
        }

        await Assert.That(schedule!.Definition.CategoryId).IsEqualTo(ElementId.InvalidElementId);
        await Assert.That(result.Outcomes[0].Message).Contains("Витражи");
        // The fallback category names come from the session language: only the table name is
        // asserted, not the labels of the panels and mullions.
        await Assert.That(result.Outcomes[0].Message).Contains("категории позиции");
    }

    private static ScheduleSpec Spec(string name, string? code, string field, params string[] categories)
        => new(name, code, "Описание", categories, new[] { field }, Array.Empty<string>());

    private static ScheduleSpec SpecWithFields(string name, string? code, string category, params string[] fields)
        => new(name, code, "Описание", new[] { category }, fields, Array.Empty<string>());

    private static IReadOnlyList<ScheduleField> Fields(ScheduleDefinition definition)
    {
        var fields = new List<ScheduleField>(definition.GetFieldCount());
        for (var index = 0; index < definition.GetFieldCount(); index++)
            fields.Add(definition.GetField(index));

        return fields;
    }

    private ViewSchedule? FindSchedule(string name)
        => _document.CollectElements().OfClass<ViewSchedule>().ToElements()
            .Cast<ViewSchedule>()
            .FirstOrDefault(schedule => schedule.Name == name);
}
