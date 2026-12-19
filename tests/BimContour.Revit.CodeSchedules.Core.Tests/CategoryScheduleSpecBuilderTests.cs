using System;
using BimContour.Revit.CodeSchedules.Core.Categories;
using BimContour.Revit.CodeSchedules.Core.Ks;

namespace BimContour.Revit.CodeSchedules.Core.Tests;

/// <summary>
///     Groups the KS table rows into one category schedule spec per unique Revit category: the
///     checked parameters of the category rows are merged into the field list and the schedule
///     name is the category name.
/// </summary>
public sealed class CategoryScheduleSpecBuilderTests
{
    private readonly CategoryScheduleSpecBuilder _builder = new();

    [Test]
    public async Task Build_OneSpecPerCategory_MergesCheckedFields()
    {
        var table = Table(
            Row("Стены", "05.01.02", Field("KS_Номер корпуса", true), Field("KS_Описание", false)),
            Row("Стены", "05.01.03.01", Field("KS_Номер корпуса", true), Field("KS_Площадь", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(1);
        await Assert.That(specs[0].CategoryName).IsEqualTo("Стены");
        await Assert.That(specs[0].Name).IsEqualTo("Стены");
        await Assert.That(specs[0].FieldNames).Count().IsEqualTo(2);
        await Assert.That(specs[0].FieldNames[0]).IsEqualTo("KS_Номер корпуса");
        await Assert.That(specs[0].FieldNames[1]).IsEqualTo("KS_Площадь");
        await Assert.That(specs[0].RowCount).IsEqualTo(2);
        await Assert.That(specs[0].CodeCount).IsEqualTo(2);
    }

    [Test]
    public async Task Build_DifferentCategories_ProduceSeparateSpecsInFirstAppearanceOrder()
    {
        var table = Table(
            Row("Стены", "05.01.02", Field("KS_Номер корпуса", true)),
            Row("Перекрытия", "05.01.02", Field("KS_Описание", true)),
            Row("Стены", "05.01.03", Field("KS_Номер корпуса", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(2);
        await Assert.That(specs[0].CategoryName).IsEqualTo("Стены");
        await Assert.That(specs[1].CategoryName).IsEqualTo("Перекрытия");
    }

    [Test]
    public async Task Build_FieldsOfLaterRows_AreAppendedInFirstAppearanceOrder()
    {
        var table = Table(
            Row("Стены", "05.01.02", Field("KS_Номер корпуса", true), Field("KS_Описание", false)),
            Row("Стены", "05.01.03", Field("KS_Описание", true), Field("KS_Площадь", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs[0].FieldNames).Count().IsEqualTo(3);
        await Assert.That(specs[0].FieldNames[0]).IsEqualTo("KS_Номер корпуса");
        await Assert.That(specs[0].FieldNames[1]).IsEqualTo("KS_Описание");
        await Assert.That(specs[0].FieldNames[2]).IsEqualTo("KS_Площадь");
    }

    [Test]
    public async Task Build_UncheckedFields_AreNotIncluded()
    {
        var table = Table(
            Row("Стены", "05.01.02", Field("KS_Номер корпуса", false), Field("KS_Описание", true)),
            Row("Стены", "05.01.03", Field("KS_Номер корпуса", false)));

        var specs = _builder.Build(table);

        await Assert.That(specs[0].FieldNames).Count().IsEqualTo(1);
        await Assert.That(specs[0].FieldNames[0]).IsEqualTo("KS_Описание");
    }

    [Test]
    public async Task Build_CategoryWithoutCodes_HasZeroCodeCount()
    {
        var table = Table(
            Row("Помещения", null, Field("KS_Номер корпуса", true)),
            Row("Помещения", null, Field("KS_Номер этажа", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(1);
        await Assert.That(specs[0].CodeCount).IsEqualTo(0);
        await Assert.That(specs[0].RowCount).IsEqualTo(2);
        await Assert.That(specs[0].FieldNames[0]).IsEqualTo("KS_Номер корпуса");
        await Assert.That(specs[0].FieldNames[1]).IsEqualTo("KS_Номер этажа");
    }

    [Test]
    public async Task Build_DuplicateCodes_CountOnce()
    {
        var table = Table(
            Row("Стены", "05.01.02", Field("KS_Номер корпуса", true)),
            Row("Стены", "05.01.02", Field("KS_Номер корпуса", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs[0].RowCount).IsEqualTo(2);
        await Assert.That(specs[0].CodeCount).IsEqualTo(1);
    }

    [Test]
    public async Task Build_CategoryNamesDifferingInCase_AreTheSameCategory()
    {
        var table = Table(
            Row("Стены", "05.01.02", Field("KS_Номер корпуса", true)),
            Row("стены", "05.01.03", Field("KS_Номер корпуса", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(1);
        await Assert.That(specs[0].CategoryName).IsEqualTo("Стены");
        await Assert.That(specs[0].RowCount).IsEqualTo(2);
    }

    [Test]
    public async Task Build_ProhibitedCharactersInCategoryName_AreSanitizedInName()
    {
        var table = Table(Row("Стены|Прочее", "05.01.02", Field("KS_Номер корпуса", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs[0].Name).IsEqualTo("Стены Прочее");
        await Assert.That(specs[0].CategoryName).IsEqualTo("Стены|Прочее");
    }

    [Test]
    public async Task Build_NamesSanitizingToTheSameName_GetNumericSuffix()
    {
        var table = Table(
            Row("Стены|Прочее", "05.01.02", Field("KS_Номер корпуса", true)),
            Row("Стены  Прочее", "05.01.03", Field("KS_Площадь", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(2);
        await Assert.That(specs[0].Name).IsEqualTo("Стены Прочее");
        await Assert.That(specs[1].Name).IsEqualTo("Стены Прочее (2)");
    }

    private static KsTable Table(params KsRow[] rows) => new("Общая", rows, Array.Empty<string>());

    private static KsRow Row(string category, string? code, params KsFieldState[] fields)
        => new("НЧ", "Статья", category, code, "Описание", fields);

    private static KsFieldState Field(string name, bool checkedState) => new(name, checkedState, null);
}
