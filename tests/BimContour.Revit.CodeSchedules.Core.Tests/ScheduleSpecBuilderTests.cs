using System;
using System.Collections.Generic;
using BimContour.Revit.CodeSchedules.Core.Classification;
using BimContour.Revit.CodeSchedules.Core.Schedules;

namespace BimContour.Revit.CodeSchedules.Core.Tests;

/// <summary>
///     Groups the classifier table rows into one schedule spec per unique code: categories and checked
///     fields are merged, code-less rows group by category, and colliding names receive a suffix.
/// </summary>
public sealed class ScheduleSpecBuilderTests
{
    private readonly ScheduleSpecBuilder _builder = new();

    [Test]
    public async Task Build_OneSpecPerCode_MergesCategoriesAndFields()
    {
        var table = Table(
            Row("Стены", "05.01.02", "Форшахта", Field("Demo_Номер корпуса", true), Field("Demo_Описание", true)),
            Row("Каркас несущий", "05.01.02", "Форшахта", Field("Demo_Номер корпуса", true), Field("Demo_Площадь", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(1);
        await Assert.That(specs[0].Name).IsEqualTo("05.01.02 Форшахта");
        await Assert.That(specs[0].Code).IsEqualTo("05.01.02");
        await Assert.That(specs[0].CategoryNames).IsEquivalentTo(new[] { "Стены", "Каркас несущий" });
        await Assert.That(specs[0].FieldNames).IsEquivalentTo(new[] { "Demo_Номер корпуса", "Demo_Описание", "Demo_Площадь" });
        await Assert.That(specs[0].Warnings).IsEmpty();
    }

    [Test]
    public async Task Build_DifferentCodes_ProduceSeparateSpecs()
    {
        var table = Table(
            Row("Стены", "05.01.02", "Форшахта", Field("Demo_Номер корпуса", true)),
            Row("Стены", "05.01.03.01", "Стена в грунте", Field("Demo_Номер корпуса", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(2);
        await Assert.That(specs[1].Name).IsEqualTo("05.01.03.01 Стена в грунте");
    }

    [Test]
    public async Task Build_CodeLessRows_GroupByCategoryAndNameByCostItem()
    {
        var table = Table(
            Row("Помещения", null, "", "Помещения", Field("Demo_Номер корпуса", true)),
            Row("Помещения", null, "", "Помещения", Field("Demo_Номер этажа", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs).Count().IsEqualTo(1);
        await Assert.That(specs[0].Name).IsEqualTo("Помещения");
        await Assert.That(specs[0].Code).IsNull();
        await Assert.That(specs[0].FieldNames).IsEquivalentTo(new[] { "Demo_Номер корпуса", "Demo_Номер этажа" });
    }

    [Test]
    public async Task Build_DifferingDescriptions_ProduceWarning()
    {
        var table = Table(
            Row("Стены", "05.01.02", "Форшахта", Field("Demo_Номер корпуса", true)),
            Row("Каркас несущий", "05.01.02", "Форшахта другая", Field("Demo_Номер корпуса", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs[0].Warnings).Count().IsEqualTo(1);
        await Assert.That(specs[0].Warnings[0]).Contains("различаются");
    }

    [Test]
    public async Task Build_UncheckedFields_AreNotIncluded()
    {
        var table = Table(
            Row("Стены", "05.01.02", "Форшахта", Field("Demo_Номер корпуса", false), Field("Demo_Описание", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs[0].FieldNames).IsEquivalentTo(new[] { "Demo_Описание" });
    }

    [Test]
    public async Task Build_SanitizedNameCollision_GetsNumericSuffix()
    {
        var table = Table(
            Row("Стены", "05.01|02", "Форшахта", Field("Demo_Номер корпуса", true)),
            Row("Стены", "05.01 02", "Форшахта", Field("Demo_Номер корпуса", true)));

        var specs = _builder.Build(table);

        await Assert.That(specs[0].Name).IsEqualTo("05.01 02 Форшахта");
        await Assert.That(specs[1].Name).IsEqualTo("05.01 02 Форшахта (2)");
    }

    private static ClassifierTable Table(params ClassifierRow[] rows) => new("Общая", rows, Array.Empty<string>());

    private static ClassifierRow Row(string category, string? code, string description, params ClassifierFieldState[] fields)
        => Row(category, code, description, "Статья", fields);

    private static ClassifierRow Row(string category, string? code, string description, string costItem, params ClassifierFieldState[] fields)
        => new("НЧ", costItem, category, code, description, fields);

    private static ClassifierFieldState Field(string name, bool checkedState) => new(name, checkedState, null);
}
