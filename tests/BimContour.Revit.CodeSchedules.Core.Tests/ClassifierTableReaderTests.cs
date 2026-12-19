using System;
using System.IO;
using BimContour.Revit.CodeSchedules.Core.Classification;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace BimContour.Revit.CodeSchedules.Core.Tests;

/// <summary>
///     Reads a fixture workbook written by OpenXml: the header row, boolean checkboxes, value pairs
///     and the rooms block whose code cell stores a checkbox instead of a code.
/// </summary>
public sealed class ClassifierTableReaderTests
{
    private readonly ClassifierTableReader _reader = new();

    private string _fixturePath = null!;

    [Before(Test)]
    public void WriteFixture()
    {
        _fixturePath = Path.Combine(Path.GetTempPath(), $"classifier-{Guid.NewGuid():N}.xlsx");
        WriteWorkbook(_fixturePath);
    }

    [After(Test)]
    public void DeleteFixture()
    {
        if (File.Exists(_fixturePath)) File.Delete(_fixturePath);
    }

    [Test]
    public async Task Read_TypicalWorkbook_ReturnsAllPositionRows()
    {
        var table = _reader.Read(_fixturePath);

        await Assert.That(table.Rows).Count().IsEqualTo(4);
        await Assert.That(table.SheetName).IsEqualTo("Общая");
    }

    [Test]
    public async Task Read_CheckboxCells_ParseBooleanValues()
    {
        var table = _reader.Read(_fixturePath);

        var formwork = table.Rows[0];
        await Assert.That(formwork.Code).IsEqualTo("05.01.02");
        await Assert.That(formwork.CategoryName).IsEqualTo("Стены");
        await Assert.That(formwork.Description).IsEqualTo("Форшахта");

        await Assert.That(Field(formwork, "Demo_Подземная часть (0 или 1)").Checked).IsTrue();
        await Assert.That(Field(formwork, "Demo_Номер корпуса").Checked).IsTrue();
        await Assert.That(Field(formwork, "Demo_Тип помещения").Checked).IsFalse();
        await Assert.That(Field(formwork, "Объем").Checked).IsFalse();

        // Only the columns of an adjacent same-named pair carry a value list: the value check views
        // are built from the paired columns, the plain checkbox columns must not become variants.
        await Assert.That(Field(formwork, "Demo_Тип помещения").IsPaired).IsTrue();
        await Assert.That(Field(formwork, "Demo_Подземная часть (0 или 1)").IsPaired).IsFalse();
        await Assert.That(Field(formwork, "Demo_Номер корпуса").IsPaired).IsFalse();
        await Assert.That(Field(formwork, "Объем").IsPaired).IsFalse();
    }

    [Test]
    public async Task Read_ValuePair_TakesCheckboxAndValueFromEitherColumn()
    {
        var table = _reader.Read(_fixturePath);

        var framing = table.Rows[1];
        var type = Field(framing, "Demo_Тип помещения");

        await Assert.That(type.Checked).IsTrue();
        await Assert.That(type.Value).IsEqualTo("Собственник (офис)");
        await Assert.That(type.IsPaired).IsTrue();
    }

    [Test]
    public async Task Read_ValuePair_ValueInSecondColumnWithEmptyFirst_IsRead()
    {
        var table = _reader.Read(_fixturePath);

        var rooms = table.Rows[2];
        var purpose = Field(rooms, "Demo_Назначение");

        await Assert.That(purpose.Value).IsEqualTo("Собственник (офис)");
        await Assert.That(purpose.IsPaired).IsTrue();
    }

    [Test]
    public async Task Read_TextCheckboxTokenInCodeCell_ProducesNullCode()
    {
        var table = _reader.Read(_fixturePath);

        var row = table.Rows.Single(r => r.CostItem == "Текстовый TRUE");
        await Assert.That(row.Code).IsNull();
    }

    [Test]
    public async Task Read_BooleanCodeCell_ProducesNullCode()
    {
        var table = _reader.Read(_fixturePath);

        var rooms = table.Rows[2];
        await Assert.That(rooms.Code).IsNull();
        await Assert.That(rooms.CategoryName).IsEqualTo("Помещения");

        // The checkbox of the pair lives in the value column here (the rooms block of the real
        // table stores the tick one column to the right) — it still checks the field.
        await Assert.That(Field(rooms, "Demo_Тип помещения").Checked).IsTrue();
    }

    [Test]
    public async Task Read_RowWithoutCategory_IsSkippedWithWarning()
    {
        var table = _reader.Read(_fixturePath);

        await Assert.That(table.Warnings).Count().IsEqualTo(1);
        await Assert.That(table.Warnings[0]).Contains("не заполнена «Категория Revit»");
    }

    [Test]
    public async Task Read_NotAWorkbook_ThrowsInvalidData()
    {
        var path = Path.Combine(Path.GetTempPath(), $"classifier-{Guid.NewGuid():N}.xlsx");
        await File.WriteAllTextAsync(path, "not a workbook");

        try
        {
            await Assert.That(() => _reader.Read(path)).Throws<InvalidDataException>();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Read_EmptyPath_ThrowsArgumentException()
    {
        await Assert.That(() => _reader.Read("   ")).Throws<ArgumentException>();
    }

    private static ClassifierFieldState Field(ClassifierRow row, string name)
    {
        return row.Fields.Single(field => field.Name == name);
    }

    private static void WriteWorkbook(string path)
    {
        using var document = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook);

        var workbookPart = document.AddWorkbookPart();
        workbookPart.Workbook = new Workbook();

        var stringsPart = workbookPart.AddNewPart<SharedStringTablePart>();
        stringsPart.SharedStringTable = new SharedStringTable();

        var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
        worksheetPart.Worksheet = new Worksheet(new SheetData());

        var sheets = workbookPart.Workbook.AppendChild(new Sheets());
        sheets.Append(new Sheet
        {
            Id = workbookPart.GetIdOfPart(worksheetPart),
            SheetId = 1,
            Name = "Общая"
        });

        var sheetData = worksheetPart.Worksheet.GetFirstChild<SheetData>()!;
        sheetData.AppendChild(Row(1,
            Text(stringsPart, "A1", "Уровень"),
            Text(stringsPart, "B1", "Статья затрат BIM"),
            Text(stringsPart, "C1", "Категория Revit"),
            Text(stringsPart, "D1", "Код по классификатору"),
            Text(stringsPart, "E1", "Описание по классификатору"),
            Text(stringsPart, "F1", "Demo_Подземная часть (0 или 1)"),
            Text(stringsPart, "G1", "Demo_Номер корпуса"),
            Text(stringsPart, "H1", "Demo_Тип помещения"),
            Text(stringsPart, "I1", "Demo_Тип помещения"),
            Text(stringsPart, "J1", "Demo_Назначение"),
            Text(stringsPart, "K1", "Demo_Назначение"),
            Text(stringsPart, "L1", "Объем")));
        sheetData.AppendChild(Row(2,
            Text(stringsPart, "A2", "ПЧ"),
            Text(stringsPart, "B2", "Форшахта"),
            Text(stringsPart, "C2", "Стены"),
            Text(stringsPart, "D2", "05.01.02"),
            Text(stringsPart, "E2", "Форшахта"),
            Bool("F2", true),
            Bool("G2", true),
            Bool("H2", false),
            Bool("I2", false),
            Bool("J2", false),
            Bool("K2", false),
            Bool("L2", false)));
        sheetData.AppendChild(Row(3,
            Text(stringsPart, "A3", "ПЧ"),
            Text(stringsPart, "B3", "Форшахта"),
            Text(stringsPart, "C3", "Каркас несущий"),
            Text(stringsPart, "D3", "05.01.02"),
            Text(stringsPart, "E3", "Форшахта"),
            Bool("F3", false),
            Bool("G3", true),
            Bool("H3", true),
            Text(stringsPart, "I3", "Собственник (офис)"),
            Bool("J3", false),
            Bool("K3", false),
            Bool("L3", true)));
        sheetData.AppendChild(Row(4,
            Text(stringsPart, "A4", "НЧ"),
            Text(stringsPart, "B4", "Помещения"),
            Text(stringsPart, "C4", "Помещения"),
            Bool("D4", true),
            Bool("F4", true),
            Bool("G4", true),
            Bool("H4", false),
            Bool("I4", true),
            Text(stringsPart, "K4", "Собственник (офис)"),
            Bool("L4", true)));
        sheetData.AppendChild(Row(6,
            Text(stringsPart, "A6", "НЧ"),
            Text(stringsPart, "D6", "05.01.03"),
            Bool("F6", true),
            Bool("G6", true)));
        sheetData.AppendChild(Row(7,
            Text(stringsPart, "A7", "НЧ"),
            Text(stringsPart, "B7", "Текстовый TRUE"),
            Text(stringsPart, "C7", "Стены"),
            Text(stringsPart, "D7", "TRUE"),
            Bool("F7", true),
            Bool("G7", true)));

        stringsPart.SharedStringTable.Count = (uint)stringsPart.SharedStringTable.Count();
    }

    private static Row Row(uint index, params Cell[] cells)
    {
        var row = new Row { RowIndex = index };
        row.Append(cells);
        return row;
    }

    private static Cell Text(SharedStringTablePart stringsPart, string reference, string text)
    {
        var strings = stringsPart.SharedStringTable;
        var index = (uint)strings.Count();
        strings.AppendChild(new SharedStringItem(new Text(text)));

        return new Cell
        {
            CellReference = reference,
            DataType = CellValues.SharedString,
            CellValue = new CellValue(index.ToString())
        };
    }

    private static Cell Bool(string reference, bool value)
    {
        return new Cell
        {
            CellReference = reference,
            DataType = CellValues.Boolean,
            CellValue = new CellValue(value ? "1" : "0")
        };
    }
}
