using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;
using BimContour.Revit.CodeSchedules.Core.Categories;
using BimContour.Revit.CodeSchedules.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.CodeSchedules.Tests;

/// <summary>
///     Revit API tests for the category half of <see cref="ScheduleCreatorService" />: a category
///     spec becomes a single-category schedule of the whole category without a code filter, starting
///     with the code, the combined family-and-type field and the count, an existing name is skipped,
///     and a category that resolves to fallback categories fails the position only.
/// </summary>
public sealed class CategoryScheduleCreatorTests : RevitApiTest
{
    private const string CodeParameterName = "Код по классификатору";

    private const string SharedParameterFileHeader =
        "# This is a Revit shared parameter file.\r\n"
        + "# Do not edit manually.\r\n"
        + "*META\tVERSION\tMINVERSION\r\n"
        + "META\t2\t1\r\n";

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
    public async Task CreateForCategories_WallsSpec_ProducesSingleCategoryScheduleWithoutFilter()
    {
        var spec = Spec("Стены", "Demo_Описание");

        var result = _creator.CreateForCategories(_document, new[] { spec }, CodeParameterName, skipExisting: true);

        await Assert.That(result.CreatedCount).IsEqualTo(1)
            .Because(result.Outcomes.Count > 0 ? result.Outcomes[0].Message : "нет результатов");
        var schedule = FindSchedule(spec.Name);
        await Assert.That(schedule).IsNotNull();
        await Assert.That(schedule!.Definition.CategoryId)
            .IsEqualTo(BuiltInCategory.OST_Walls.ToCategory(_document)!.Id);

        // A category schedule shows the whole category: no equality filter on the code.
        await Assert.That(schedule.Definition.GetFilterCount()).IsEqualTo(0);

        var fields = Fields(schedule.Definition);
        await Assert.That(fields.Any(field => field.FieldType == ScheduleFieldType.Count)).IsTrue();

        var combinedIsSchedulable = IsSchedulable(schedule.Definition, BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM);
        if (combinedIsSchedulable)
        {
            await Assert.That(fields.Count(field =>
                field.ParameterId.IsParameter(BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM))).IsEqualTo(1);
        }
        else
        {
            // The combined field is not offered for a single-category schedule in every Revit
            // version: the separate family and type fields stand in for it.
            await Assert.That(fields.Count(field =>
                field.ParameterId.IsParameter(BuiltInParameter.ELEM_FAMILY_PARAM))).IsEqualTo(1);
            await Assert.That(fields.Count(field =>
                field.ParameterId.IsParameter(BuiltInParameter.ELEM_TYPE_PARAM))).IsEqualTo(1);
        }

        // The code parameter is not bound in the fixture model: the outcome states the skipped field.
        await Assert.That(result.Outcomes[0].Message).Contains(CodeParameterName);
    }

    [Test]
    public async Task CreateForCategories_BoundCodeParameter_ComesFirstBeforeFamilyAndTypeAndCount()
    {
        var sharedFile = Path.Combine(Path.GetTempPath(), $"BimContourCodeSchedules-{Guid.NewGuid():N}.txt");
        var previousSharedFile = Application.SharedParametersFilename;
        File.WriteAllText(sharedFile, SharedParameterFileHeader, Encoding.Unicode);
        Application.SharedParametersFilename = sharedFile;

        try
        {
            var file = Application.OpenSharedParameterFile()!;
            var group = file.Groups.Create("BimContour CodeSchedules Category Tests");
            var definition = group.Definitions.Create(
                new ExternalDefinitionCreationOptions(CodeParameterName, SpecTypeId.String.Text));

            using (var transaction = new Transaction(_document, "Test: bind the category code parameter"))
            {
                transaction.Start();
                _document.ParameterBindings.Insert(
                    definition,
                    Application.Create.NewTypeBinding(Categories(BuiltInCategory.OST_Walls)),
                    GroupTypeId.Data);
                transaction.Commit();
            }

            var spec = Spec("Стены", "Demo_Описание");

            var result = _creator.CreateForCategories(
                _document, new[] { spec }, CodeParameterName, skipExisting: true);

            await Assert.That(result.CreatedCount).IsEqualTo(1)
                .Because(result.Outcomes.Count > 0 ? result.Outcomes[0].Message : "нет результатов");
            var schedule = FindSchedule(spec.Name);
            await Assert.That(schedule).IsNotNull();

            // The main fields go in the requested order: the code, then the family-and-type field
            // (combined, or its separate fallback), then the count.
            var fields = Fields(schedule!.Definition);
            await Assert.That(fields[0].GetName()).IsEqualTo(CodeParameterName);
            await Assert.That(CountIndex(fields)).IsGreaterThan(1);
            await Assert.That(result.Outcomes[0].Message).DoesNotContain(CodeParameterName);
        }
        finally
        {
            Application.SharedParametersFilename = previousSharedFile ?? string.Empty;
            try
            {
                File.Delete(sharedFile);
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (IOException)
            {
            }
        }
    }

    [Test]
    public async Task CreateForCategories_ExistingName_IsSkipped()
    {
        var spec = Spec("Стены", "Demo_Описание");

        var first = _creator.CreateForCategories(_document, new[] { spec }, CodeParameterName, skipExisting: true);
        var second = _creator.CreateForCategories(_document, new[] { spec }, CodeParameterName, skipExisting: true);

        await Assert.That(first.CreatedCount).IsEqualTo(1);
        await Assert.That(second.SkippedCount).IsEqualTo(1);
        await Assert.That(second.Outcomes[0].Status).IsEqualTo(ScheduleOutcomeStatus.Skipped);
    }

    [Test]
    public async Task CreateForCategories_SkippingDisabled_GetsNumericSuffix()
    {
        var spec = Spec("Стены", "Demo_Описание");

        var first = _creator.CreateForCategories(_document, new[] { spec }, CodeParameterName, skipExisting: true);
        var second = _creator.CreateForCategories(_document, new[] { spec }, CodeParameterName, skipExisting: false);

        await Assert.That(first.CreatedCount).IsEqualTo(1);
        await Assert.That(second.CreatedCount).IsEqualTo(1);
        await Assert.That(second.Outcomes[0].Message).Contains("Стены (2)");
        await Assert.That(second.Outcomes[0].CreatedName).IsEqualTo("Стены (2)");
        await Assert.That(FindSchedule("Стены (2)")).IsNotNull();
    }

    [Test]
    public async Task CreateForCategories_UnknownCategory_FailsThePositionOnly()
    {
        var failing = Spec("Несуществующая категория", "Demo_Описание");
        var healthy = Spec("Стены", "Demo_Описание");

        var result = _creator.CreateForCategories(
            _document, new[] { failing, healthy }, CodeParameterName, skipExisting: true);

        await Assert.That(result.FailedCount).IsEqualTo(1);
        await Assert.That(result.CreatedCount).IsEqualTo(1);
        await Assert.That(result.Outcomes[0].Message).Contains("не найдена");
        await Assert.That(FindSchedule(failing.Name)).IsNull();
        await Assert.That(FindSchedule(healthy.Name)).IsNotNull();
    }

    [Test]
    public async Task CreateForCategories_VitrazhiFallback_FailsBecauseItIsNotOneCategory()
    {
        var spec = Spec("Витражи", "Demo_Описание");

        var result = _creator.CreateForCategories(_document, new[] { spec }, CodeParameterName, skipExisting: true);

        if (Category.GetCategory(_document, BuiltInCategory.OST_Curtain_Systems) is not null)
        {
            // The document has curtain systems: the category resolves to its own category.
            await Assert.That(result.CreatedCount).IsEqualTo(1);
            await Assert.That(FindSchedule(spec.Name)).IsNotNull();
            return;
        }

        // The fallback stands for the panels and mullions categories, and the API cannot limit a
        // schedule to a chosen set: the category schedule is impossible.
        await Assert.That(result.FailedCount).IsEqualTo(1);
        await Assert.That(result.Outcomes[0].Message).Contains("отсутствует в модели");
        await Assert.That(FindSchedule(spec.Name)).IsNull();
    }

    private CategorySet Categories(params BuiltInCategory[] builtInCategories)
    {
        var categories = Application.Create.NewCategorySet();
        foreach (var builtInCategory in builtInCategories)
            categories.Insert(builtInCategory.ToCategory(_document)!);

        return categories;
    }

    private static CategoryScheduleSpec Spec(string category, params string[] fields)
        => new(category, category, 1, 1, fields);

    private static bool IsSchedulable(ScheduleDefinition definition, BuiltInParameter builtInParameter)
        => definition.GetSchedulableFields()
            .Any(candidate => candidate.ParameterId.IsParameter(builtInParameter));

    private static int CountIndex(IReadOnlyList<ScheduleField> fields)
    {
        for (var index = 0; index < fields.Count; index++)
        {
            if (fields[index].FieldType == ScheduleFieldType.Count) return index;
        }

        return -1;
    }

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
