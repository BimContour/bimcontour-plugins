using System;
using System.Linq;
using BimContour.Revit.CodeSchedules.Core.CheckViews;
using BimContour.Revit.CodeSchedules.Core.Classification;

namespace BimContour.Revit.CodeSchedules.Core.Tests;

/// <summary>
///     Builds the value check views directly from in-memory classifier rows (no workbook): one spec per
///     (code, paired parameter, value) triple, with the view and template names, the value filter,
///     the union of the code's categories and the first-appearance order of codes, parameters and
///     values.
/// </summary>
public sealed class CheckValueViewSpecBuilderTests
{
    private const string ValueParameter = "Demo_Тип помещения";

    [Test]
    public async Task Build_OnePairedParameter_ProducesSpecPerValue()
    {
        var table = Table(
            Row("12.03", "Стены", "", Pair(ValueParameter, "Собственник (офис)")),
            Row("12.03", "Перекрытия", "", Pair(ValueParameter, "МОП")),
            Row("12.03", "Помещения", "Перегородки", Pair(ValueParameter, "Технические помещения")),
            Row("12.03", "Стены", "", Pair(ValueParameter, "Собственник (офис)")));

        var specs = CheckValueViewSpecBuilder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(3);
        await Assert.That(specs[0].Code).IsEqualTo("12.03");
        await Assert.That(specs[0].Description).IsEqualTo("Перегородки");
        await Assert.That(specs[0].CategoryNames).Count().IsEqualTo(3);
        await Assert.That(specs[0].CategoryNames[0]).IsEqualTo("Стены");
        await Assert.That(specs[0].CategoryNames[1]).IsEqualTo("Перекрытия");
        await Assert.That(specs[0].CategoryNames[2]).IsEqualTo("Помещения");
        await Assert.That(specs[0].ViewName).IsEqualTo("12.03 Собственник (офис)");
        await Assert.That(specs[0].TemplateName).IsEqualTo("Шаблон 12.03 Собственник (офис)");
        await Assert.That(specs[1].ViewName).IsEqualTo("12.03 МОП");
        await Assert.That(specs[2].ViewName).IsEqualTo("12.03 Технические помещения");

        using (Assert.Multiple())
        {
            await Assert.That(specs[0].ValueFilter).IsNotNull();
            await Assert.That(specs[0].ValueFilter!.ParameterName).IsEqualTo(ValueParameter);
            await Assert.That(specs[0].ValueFilter!.Value).IsEqualTo("Собственник (офис)");
            await Assert.That(specs[1].ValueFilter!.Value).IsEqualTo("МОП");
            await Assert.That(specs[2].ValueFilter!.Value).IsEqualTo("Технические помещения");
        }
    }

    [Test]
    public async Task Build_Keys_AreUniqueAndContainTriple()
    {
        var table = Table(
            Row("12.03", "Стены", "",
                Pair(ValueParameter, "Собственник (офис)"),
                Pair("Demo_Назначение", "Служебные")),
            Row("12.03", "Стены", "", Pair(ValueParameter, "МОП")),
            Row("12.01", "Стены", "", Pair(ValueParameter, "Собственник (офис)")));

        var specs = CheckValueViewSpecBuilder.Build(table);
        var keys = specs.Select(spec => spec.Key).Distinct(StringComparer.Ordinal).ToList();

        await Assert.That(specs).Count().IsEqualTo(4);
        await Assert.That(keys).Count().IsEqualTo(4);

        foreach (var spec in specs)
        {
            await Assert.That(spec.Key).Contains(spec.Code);
            await Assert.That(spec.Key).Contains(spec.ValueFilter!.ParameterName);
            await Assert.That(spec.Key).Contains(spec.ValueFilter!.Value);
        }
    }

    [Test]
    public async Task Build_Order_IsFirstAppearanceOfCodeParameterAndValue()
    {
        var table = Table(
            Row("12.03", "Стены", "",
                Pair(ValueParameter, "МОП"),
                Pair("Demo_Назначение", "Служебные")),
            Row("12.03", "Стены", "", Pair(ValueParameter, "Собственник (офис)")),
            Row("12.01", "Стены", "", Pair(ValueParameter, "МОП")));

        var specs = CheckValueViewSpecBuilder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(4);
        await Assert.That(specs[0].ViewName).IsEqualTo("12.03 МОП (Demo_Тип помещения)");
        await Assert.That(specs[1].ViewName).IsEqualTo("12.03 Собственник (офис) (Demo_Тип помещения)");
        await Assert.That(specs[2].ViewName).IsEqualTo("12.03 Служебные (Demo_Назначение)");
        await Assert.That(specs[3].ViewName).IsEqualTo("12.01 МОП");
    }

    [Test]
    public async Task Build_ValuesDifferingInCaseOrPadding_AreDeduplicated()
    {
        var table = Table(
            Row("12.03", "Стены", "", Pair(ValueParameter, "Собственник (офис)")),
            Row("12.03", "Стены", "", Pair(ValueParameter, " собственник (офис) ")),
            Row("12.03", "Стены", "", Pair(ValueParameter, "Собственник (офис) ")));

        var specs = CheckValueViewSpecBuilder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(1);
        await Assert.That(specs[0].ValueFilter!.Value).IsEqualTo("Собственник (офис)");
        await Assert.That(specs[0].ViewName).IsEqualTo("12.03 Собственник (офис)");
    }

    [Test]
    public async Task Build_MultipleValueParameters_QualifiesNamesWithParameter()
    {
        var table = Table(
            Row("12.03", "Стены", "",
                Pair(ValueParameter, "МОП"),
                Pair("Demo_Назначение", "Служебные")));

        var specs = CheckValueViewSpecBuilder.Build(table);
        var names = new[] { specs[0].ViewName, specs[1].ViewName }
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        await Assert.That(specs).Count().IsEqualTo(2);
        await Assert.That(names).Count().IsEqualTo(2);
        await Assert.That(specs[0].ViewName).IsEqualTo("12.03 МОП (Demo_Тип помещения)");
        await Assert.That(specs[0].TemplateName).IsEqualTo("Шаблон 12.03 МОП (Demo_Тип помещения)");
        await Assert.That(specs[1].ViewName).IsEqualTo("12.03 Служебные (Demo_Назначение)");
        await Assert.That(specs[0].Key).IsNotEqualTo(specs[1].Key);
    }

    [Test]
    public async Task Build_RowsWithoutCode_AreSkipped()
    {
        var table = Table(
            Row(null, "Помещения", "", Pair(ValueParameter, "Собственник (офис)")),
            Row("12.03", "Стены", "Перегородки", Pair(ValueParameter, "МОП")));

        var specs = CheckValueViewSpecBuilder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(1);
        await Assert.That(specs[0].Code).IsEqualTo("12.03");
        await Assert.That(specs[0].ViewName).IsEqualTo("12.03 МОП");
    }

    [Test]
    public async Task Build_UnpairedFieldWithValue_IsIgnored()
    {
        var table = Table(
            Row("12.03", "Стены", "", new ClassifierFieldState("Demo_Назначение", true, "Служебные")),
            Row("12.01", "Стены", "Форшахта",
                new ClassifierFieldState("Demo_Назначение", true, "Служебные"),
                Pair(ValueParameter, "МОП")));

        var specs = CheckValueViewSpecBuilder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(1);
        await Assert.That(specs[0].Code).IsEqualTo("12.01");
        await Assert.That(specs[0].ViewName).IsEqualTo("12.01 МОП");
        await Assert.That(specs[0].ValueFilter!.ParameterName).IsEqualTo(ValueParameter);
    }

    [Test]
    public async Task Build_EmptyPairedValues_AreIgnored()
    {
        var table = Table(
            Row("12.03", "Стены", "",
                Pair(ValueParameter, null),
                Pair(ValueParameter, "   ")),
            Row("12.01", "Стены", "", Pair(ValueParameter, "МОП")));

        var specs = CheckValueViewSpecBuilder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(1);
        await Assert.That(specs[0].Code).IsEqualTo("12.01");
    }

    [Test]
    public async Task Build_ProhibitedCharactersInValue_AreSanitized()
    {
        var table = Table(Row("12.03", "Стены", "", Pair(ValueParameter, "Собственник|офис")));

        var specs = CheckValueViewSpecBuilder.Build(table);

        await Assert.That(specs[0].ViewName).IsEqualTo("12.03 Собственник офис");
        await Assert.That(specs[0].TemplateName).IsEqualTo("Шаблон 12.03 Собственник офис");
        await Assert.That(specs[0].ValueFilter!.Value).IsEqualTo("Собственник|офис");
    }

    [Test]
    public async Task Build_SanitizedNamesColliding_GetNumericSuffix()
    {
        var table = Table(
            Row("12.03", "Стены", "", Pair(ValueParameter, "Собственник|офис")),
            Row("12.03", "Стены", "", Pair(ValueParameter, "Собственник офис")));

        var specs = CheckValueViewSpecBuilder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(2);
        await Assert.That(specs[0].ViewName).IsEqualTo("12.03 Собственник офис");
        await Assert.That(specs[1].ViewName).IsEqualTo("12.03 Собственник офис (2)");
        await Assert.That(specs[0].TemplateName).IsEqualTo("Шаблон 12.03 Собственник офис");
        await Assert.That(specs[1].TemplateName).IsEqualTo("Шаблон 12.03 Собственник офис (2)");
        await Assert.That(specs[0].Key).IsNotEqualTo(specs[1].Key);
    }

    [Test]
    public async Task Build_EmptyTable_ReturnsEmptyList()
    {
        var specs = CheckValueViewSpecBuilder.Build(
            new ClassifierTable("Общая", Array.Empty<ClassifierRow>(), Array.Empty<string>()));

        await Assert.That(specs).IsEmpty();
    }

    [Test]
    public async Task Build_NullTable_Throws()
    {
        await Assert.That(() => CheckValueViewSpecBuilder.Build(null!)).Throws<ArgumentNullException>();
    }

    private static ClassifierTable Table(params ClassifierRow[] rows) =>
        new("Общая", rows, Array.Empty<string>());

    private static ClassifierRow Row(string? code, string category, string description, params ClassifierFieldState[] fields) =>
        new(string.Empty, string.Empty, category, code, description, fields);

    private static ClassifierFieldState Pair(string name, string? value) =>
        new(name, true, value, isPaired: true);
}
