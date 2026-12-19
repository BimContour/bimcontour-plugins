using BimContour.Revit.ModelComparer.Core.Classification;
using BimContour.Revit.ModelComparer.Core.Parameters;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     The required parameters of a classifier code derived from the classifier table: the union of the
///     active checkboxes over the rows of the code, in the order of their first appearance, without
///     the parameters Revit computes; the code description and the missing-code lookups.
/// </summary>
/// <remarks>
///     Reads a classifier workbook built by <see cref="TempClassifierWorkbook" />, so it shares the
///     <c>classifier-workbook</c> <c>NotInParallel</c> key with <see cref="ClassifierTableReaderTests" /> —
///     System.IO.Packaging is not thread-safe across concurrent <c>Package.Open</c> calls.
/// </remarks>
[NotInParallel("classifier-workbook")]
public sealed class ParameterRequirementTableTests
{
    private readonly ClassifierTableReader _reader = new();

    [Test]
    public async Task RequiredParameters_AreTheUnionOfTheCheckedFieldsInFirstAppearanceOrder()
    {
        var table = Build(
            Row("12.03", string.Empty, ("Demo_Номер корпуса", true), ("Demo_Тип помещения", false)),
            Row("12.03", string.Empty, ("Demo_Тип помещения", true), ("Demo_Номер этажа", true)));

        await Assert.That(string.Join(";", table.RequiredParametersOf("12.03")))
            .IsEqualTo("Demo_Номер корпуса;Demo_Тип помещения;Demo_Номер этажа");
    }

    [Test]
    public async Task RequiredParameters_DoNotRepeatWithinTheCode()
    {
        var table = Build(
            Row("12.03", string.Empty, ("Demo_Номер корпуса", true)),
            Row("12.03", string.Empty, ("Demo_Номер корпуса", true)));

        await Assert.That(table.RequiredParametersOf("12.03").Count).IsEqualTo(1);
    }

    [Test]
    public async Task UncheckedFields_AreNotRequired()
    {
        var table = Build(Row("12.03", string.Empty, ("Demo_Номер корпуса", false), ("Demo_Тип помещения", false)));

        await Assert.That(table.RequiredParametersOf("12.03")).IsEmpty();
    }

    [Test]
    public async Task ComputedParameters_AreExcludedInEverySpellingAndCase()
    {
        var table = Build(Row(
            "12.03",
            string.Empty,
            ("Объем", true),
            ("Объём", true),
            ("объем", true),
            ("Площадь", true),
            ("площадь", true),
            ("Длина", true),
            ("Высота", true),
            ("Demo_Номер корпуса", true)));

        await Assert.That(string.Join(";", table.RequiredParametersOf("12.03"))).IsEqualTo("Demo_Номер корпуса");
    }

    [Test]
    public async Task Codes_AreSortedOrdinal()
    {
        var table = Build(
            Row("12.03", string.Empty),
            Row("Б", string.Empty),
            Row("05.01.02", string.Empty));

        await Assert.That(string.Join(";", table.Codes)).IsEqualTo("05.01.02;12.03;Б");
    }

    [Test]
    public async Task Description_IsTheFirstNonEmptyValueOfTheCode()
    {
        var table = Build(
            Row("12.03", string.Empty, ("Demo_Номер корпуса", true)),
            Row("12.03", "Стены наружные", ("Demo_Номер корпуса", true)),
            Row("12.03", "Другое описание", ("Demo_Номер корпуса", true)));

        await Assert.That(table.DescriptionOf("12.03")).IsEqualTo("Стены наружные");
    }

    [Test]
    public async Task Description_OfACodeWithoutDescription_IsEmpty()
    {
        var table = Build(Row("12.03", string.Empty));

        await Assert.That(table.DescriptionOf("12.03")).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task RowsOfTheSameCode_AreMergedIgnoringCase()
    {
        var table = Build(
            Row("AbC", string.Empty, ("Demo_Первый", true)),
            Row("abc", string.Empty, ("Demo_Второй", true)));

        await Assert.That(table.Codes.Count).IsEqualTo(1);
        await Assert.That(table.Codes[0]).IsEqualTo("AbC");
        await Assert.That(table.TryGet("ABC", out var requirement)).IsTrue();
        await Assert.That(string.Join(";", requirement.Parameters)).IsEqualTo("Demo_Первый;Demo_Второй");
    }

    [Test]
    public async Task CodeLessRows_AreIgnored()
    {
        var table = Build(
            Row(null, string.Empty, ("Demo_Тип помещения", true)),
            Row("12.03", string.Empty, ("Demo_Номер корпуса", true)));

        await Assert.That(string.Join(";", table.Codes)).IsEqualTo("12.03");
        await Assert.That(string.Join(";", table.RequiredParametersOf("12.03"))).IsEqualTo("Demo_Номер корпуса");
    }

    [Test]
    public async Task RequirementsOfDifferentCodes_AreSeparate()
    {
        var table = Build(
            Row("12.03", string.Empty, ("Demo_Номер корпуса", true)),
            Row("12.04", string.Empty, ("Demo_Тип помещения", true)));

        await Assert.That(string.Join(";", table.Codes)).IsEqualTo("12.03;12.04");
        await Assert.That(string.Join(";", table.RequiredParametersOf("12.03"))).IsEqualTo("Demo_Номер корпуса");
        await Assert.That(string.Join(";", table.RequiredParametersOf("12.04"))).IsEqualTo("Demo_Тип помещения");
    }

    [Test]
    public async Task TryGet_OfAnUnknownCode_ReturnsFalseAndNoRequirement()
    {
        var table = Build(Row("12.03", string.Empty));

        await Assert.That(table.TryGet("99.99", out var requirement)).IsFalse();
        await Assert.That(requirement).IsNull();
        await Assert.That(table.TryGet(null, out _)).IsFalse();
        await Assert.That(table.TryGet("   ", out _)).IsFalse();
    }

    [Test]
    public async Task TryGet_TrimsTheCodeAndIgnoresCase()
    {
        var table = Build(Row("AbC.01", string.Empty, ("Demo_Первый", true)));

        await Assert.That(table.TryGet("  abc.01  ", out var requirement)).IsTrue();
        await Assert.That(requirement.Code).IsEqualTo("AbC.01");
    }

    [Test]
    public async Task RequiredParametersOf_AnUnknownCode_IsEmpty()
    {
        var table = Build(Row("12.03", string.Empty, ("Demo_Номер корпуса", true)));

        await Assert.That(table.RequiredParametersOf("99.99")).IsEmpty();
        await Assert.That(table.RequiredParametersOf(null)).IsEmpty();
    }

    [Test]
    public async Task DescriptionOf_AnUnknownCode_IsEmpty()
    {
        var table = Build(Row("12.03", "Стены наружные"));

        await Assert.That(table.DescriptionOf("99.99")).IsEqualTo(string.Empty);
        await Assert.That(table.DescriptionOf(null)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Constructor_WithNullTable_ThrowsArgumentNullException()
    {
        await Assert.That(() => new ParameterRequirementTable(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task DerivedFromWorkbook_ReadsTheRealTableShape()
    {
        using var workbook = TempClassifierWorkbook.Create();
        var table = new ParameterRequirementTable(_reader.Read(workbook.Path));

        // The real table's code «12.03» requires exactly the four parameters of the fixture; the
        // computed ones (Объем, Площадь, Длина, Высота) are ticked in the rows and must be excluded.
        await Assert.That(string.Join(";", table.Codes)).IsEqualTo("05.01.02;12.03");
        await Assert.That(string.Join(";", table.RequiredParametersOf("12.03"))).IsEqualTo(
            "Demo_Подземная часть (0 или 1);Demo_Номер корпуса;Demo_Номер этажа;Demo_Тип помещения");
        await Assert.That(table.DescriptionOf("12.03")).IsEqualTo("Стены наружные");

        // The allowed value in the second column of a pair is not a required mark.
        await Assert.That(string.Join(";", table.RequiredParametersOf("05.01.02")))
            .IsEqualTo("Demo_Подземная часть (0 или 1);Demo_Назначение");
    }

    [Test]
    public async Task RequiredParametersOfCategory_AreTheUnionOfTheCheckedCodeLessRowsInFirstAppearanceOrder()
    {
        var table = Build(
            RowIn("Помещения", null, "Помещения", ("Demo_Тип помещения", true), ("Demo_Номер этажа", false)),
            RowIn("Помещения", null, "Помещения", ("Demo_Номер этажа", true), ("Demo_Номер корпуса", true)),
            RowIn("Помещения", null, "Помещения", ("Demo_Номер этажа", true)));

        await Assert.That(string.Join(";", table.RequiredParametersOfCategory("Помещения")))
            .IsEqualTo("Demo_Тип помещения;Demo_Номер этажа;Demo_Номер корпуса");
    }

    [Test]
    public async Task RequiredParametersOfCategory_ExcludeTheComputedParameters()
    {
        var table = Build(RowIn(
            "Помещения",
            null,
            "Помещения",
            ("Объем", true),
            ("Объём", true),
            ("площадь", true),
            ("Длина", true),
            ("Высота", true),
            ("Demo_Тип помещения", true)));

        await Assert.That(string.Join(";", table.RequiredParametersOfCategory("Помещения")))
            .IsEqualTo("Demo_Тип помещения");
    }

    [Test]
    public async Task RequiredParametersOfCategory_IgnoresTheRowsWithACode()
    {
        var table = Build(
            RowIn("Помещения", "12.03", "Стены наружные", ("Demo_Номер корпуса", true)),
            RowIn("Помещения", null, "Помещения", ("Demo_Тип помещения", true)));

        await Assert.That(string.Join(";", table.RequiredParametersOfCategory("Помещения")))
            .IsEqualTo("Demo_Тип помещения");
    }

    [Test]
    public async Task RequiredParametersOfCategory_IgnoresTheCategoryCase()
    {
        var table = Build(RowIn("Помещения", null, "Помещения", ("Demo_Тип помещения", true)));

        await Assert.That(string.Join(";", table.RequiredParametersOfCategory("помещения")))
            .IsEqualTo("Demo_Тип помещения");
        await Assert.That(string.Join(";", table.RequiredParametersOfCategory("  ПОМЕЩЕНИЯ  ")))
            .IsEqualTo("Demo_Тип помещения");
    }

    [Test]
    public async Task RequiredParametersOfCategory_OfAnUnknownCategory_IsEmpty()
    {
        var table = Build(RowIn("Помещения", null, "Помещения", ("Demo_Тип помещения", true)));

        await Assert.That(table.RequiredParametersOfCategory("Стены")).IsEmpty();
        await Assert.That(table.RequiredParametersOfCategory("Помещени")).IsEmpty();
        await Assert.That(table.RequiredParametersOfCategory(null)).IsEmpty();
        await Assert.That(table.RequiredParametersOfCategory(string.Empty)).IsEmpty();
        await Assert.That(table.RequiredParametersOfCategory("   ")).IsEmpty();
    }

    [Test]
    public async Task Categories_AreTheCodeLessCategoriesSortedOrdinal()
    {
        var table = Build(
            RowIn("Стены", null, "Помещения", ("Demo_Номер этажа", true)),
            RowIn("Помещения", null, "Помещения", ("Demo_Тип помещения", true)),
            RowIn("Балки", "12.03", string.Empty, ("Demo_Номер корпуса", true)));

        await Assert.That(string.Join(";", table.Categories)).IsEqualTo("Помещения;Стены");
    }

    [Test]
    public async Task Categories_MergeTheCaseVariantsOfOneCategory()
    {
        var table = Build(
            RowIn("Помещения", null, "Помещения", ("Demo_Тип помещения", true)),
            RowIn("помещения", null, "Помещения", ("Demo_Номер этажа", true)));

        await Assert.That(table.Categories.Count).IsEqualTo(1);
        await Assert.That(table.Categories[0]).IsEqualTo("Помещения");
        await Assert.That(string.Join(";", table.RequiredParametersOfCategory("ПОМЕЩЕНИЯ")))
            .IsEqualTo("Demo_Тип помещения;Demo_Номер этажа");
    }

    [Test]
    public async Task DerivedFromWorkbook_ReadsTheRoomsBlock()
    {
        using var workbook = TempClassifierWorkbook.Create();
        var table = new ParameterRequirementTable(_reader.Read(workbook.Path));

        // The rooms block stores a checkbox in the code cell, so its rows have no code; the
        // code-less «Стены» row of the fixture holds the text «TRUE» instead of a code.
        await Assert.That(string.Join(";", table.Categories)).IsEqualTo("Помещения;Стены");
        await Assert.That(string.Join(";", table.RequiredParametersOfCategory("Помещения")))
            .IsEqualTo("Demo_Тип помещения");
        await Assert.That(string.Join(";", table.RequiredParametersOfCategory("стены")))
            .IsEqualTo("Demo_Подземная часть (0 или 1);Demo_Номер корпуса");
    }

    private static ParameterRequirementTable Build(params ClassifierRow[] rows) =>
        new(new ClassifierTable("Общая", rows, Array.Empty<string>()));

    private static ClassifierRow Row(string? code, string description, params (string Name, bool Checked)[] fields) =>
        RowIn("Стены", code, description, fields);

    private static ClassifierRow RowIn(
        string category,
        string? code,
        string description,
        params (string Name, bool Checked)[] fields) =>
        new(
            level: "ПЧ",
            costItem: string.Empty,
            categoryName: category,
            code: code,
            description: description,
            fields: fields
                .Select(field => new ClassifierFieldState(field.Name, field.Checked, null))
                .ToList());
}
