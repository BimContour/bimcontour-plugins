using System;
using System.IO;
using BimContour.Revit.AssignerClass.Core.Import;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace BimContour.Revit.AssignerClass.Core.Tests;

/// <summary>
///     Reads a fixture workbook written by OpenXml: the header row, duplicate codes, checkbox code
///     cells and the missing-description variations.
/// </summary>
public sealed class KsClassifierTableReaderTests
{
    private readonly KsClassifierTableReader _reader = new();

    private string _fixturePath = null!;

    [Before(Test)]
    public void WriteFixture()
    {
        _fixturePath = Path.Combine(Path.GetTempPath(), $"ks-classifier-{Guid.NewGuid():N}.xlsx");
        WriteWorkbook(_fixturePath);
    }

    [After(Test)]
    public void DeleteFixture()
    {
        if (File.Exists(_fixturePath)) File.Delete(_fixturePath);
    }

    [Test]
    public async Task Read_TypicalWorkbook_ReturnsUniqueCodesInWorkbookOrder()
    {
        var entries = _reader.Read(_fixturePath);

        await Assert.That(entries).Count().IsEqualTo(3);
        await Assert.That(entries[0].Code).IsEqualTo("05.01.02");
        await Assert.That(entries[0].Title).IsEqualTo("Форшахта");
        await Assert.That(entries[1].Code).IsEqualTo("05.02.01");
        await Assert.That(entries[2].Code).IsEqualTo("07.01.01.01");
    }

    [Test]
    public async Task Read_DuplicateCode_MergesIntoOneEntry()
    {
        var entries = _reader.Read(_fixturePath);

        var formwork = entries.Single(entry => entry.Code == "05.01.02");
        await Assert.That(formwork.Title).IsEqualTo("Форшахта");
    }

    [Test]
    public async Task Read_DuplicateCode_FirstRowWithoutDescription_TakesDescriptionOfLaterRow()
    {
        var entries = _reader.Read(_fixturePath);

        var costItem = entries.Single(entry => entry.Code == "07.01.01.01");
        await Assert.That(costItem.Title).IsEqualTo("Описание из второй строки");
    }

    [Test]
    public async Task Read_EmptyDescriptionCell_ProducesNullTitle()
    {
        var entries = _reader.Read(_fixturePath);

        var pile = entries.Single(entry => entry.Code == "05.02.01");
        await Assert.That(pile.Title).IsNull();
    }

    [Test]
    public async Task Read_TypicalWorkbook_IgnoresTheCategoryColumn()
    {
        var entries = _reader.Read(_fixturePath);

        // «Категория Revit» is imported by CodeSchedules; AssignerClass positions carry no categories.
        await Assert.That(entries[0].Code).IsEqualTo("05.01.02");
        await Assert.That(entries[0].Title).IsEqualTo("Форшахта");
    }

    [Test]
    public async Task Read_BooleanCodeCell_IsSkipped()
    {
        var entries = _reader.Read(_fixturePath);

        await Assert.That(entries.Any(entry => entry.Code == "06.01.01")).IsFalse();
    }

    [Test]
    public async Task Read_CheckboxTokenCodeCell_IsSkipped()
    {
        var entries = _reader.Read(_fixturePath);

        await Assert.That(entries.Any(entry => entry.Code == "TRUE")).IsFalse();
    }

    [Test]
    public async Task Read_RowWithoutCode_IsSkipped()
    {
        var entries = _reader.Read(_fixturePath);

        // The header row itself and the row without any cell in the code column.
        await Assert.That(entries).Count().IsEqualTo(3);
    }

    [Test]
    public async Task Read_WorkbookWithoutCodeHeader_ThrowsInvalidData()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ks-classifier-{Guid.NewGuid():N}.xlsx");
        WriteWorkbook(path, withCodeHeader: false);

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
    public async Task Read_NotAWorkbook_ThrowsInvalidData()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ks-classifier-{Guid.NewGuid():N}.xlsx");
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

    private static void WriteWorkbook(string path, bool withCodeHeader = true)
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
            Text(stringsPart, "D1", withCodeHeader ? "Код по классификатору" : "Код"),
            Text(stringsPart, "E1", "Описание по классификатору"),
            Text(stringsPart, "F1", "Объем")));
        sheetData.AppendChild(Row(2,
            Text(stringsPart, "A2", "ПЧ"),
            Text(stringsPart, "B2", "Форшахта"),
            Text(stringsPart, "C2", "Стены"),
            Text(stringsPart, "D2", "05.01.02"),
            Text(stringsPart, "E2", "Форшахта"),
            Bool("F2", true)));
        sheetData.AppendChild(Row(3,
            Text(stringsPart, "A3", "ПЧ"),
            Text(stringsPart, "B3", "Форшахта"),
            Text(stringsPart, "C3", "Каркас несущий"),
            Text(stringsPart, "D3", "05.01.02"),
            Text(stringsPart, "E3", "Форшахта"),
            Bool("F3", false)));
        sheetData.AppendChild(Row(4,
            Text(stringsPart, "A4", "НЧ"),
            Text(stringsPart, "B4", "Помещения"),
            Text(stringsPart, "C4", "Помещения"),
            Bool("D4", true),
            Bool("F4", true)));
        sheetData.AppendChild(Row(5,
            Text(stringsPart, "A5", "ПЧ"),
            Text(stringsPart, "B5", "Сваи"),
            Text(stringsPart, "C5", "Несущие колонны"),
            Text(stringsPart, "D5", "05.02.01"),
            Bool("F5", true)));
        sheetData.AppendChild(Row(7,
            Text(stringsPart, "A7", "НЧ"),
            Text(stringsPart, "B7", "Текстовый TRUE"),
            Text(stringsPart, "C7", "Стены"),
            Text(stringsPart, "D7", "TRUE"),
            Bool("F7", true)));
        sheetData.AppendChild(Row(8,
            Text(stringsPart, "A8", "НЧ"),
            Text(stringsPart, "C8", "Стены")));
        sheetData.AppendChild(Row(9,
            Text(stringsPart, "A9", "ПЧ"),
            Text(stringsPart, "B9", "Статья затрат"),
            Text(stringsPart, "C9", "Стены"),
            Text(stringsPart, "D9", "07.01.01.01"),
            Bool("F9", true)));
        sheetData.AppendChild(Row(10,
            Text(stringsPart, "A10", "ПЧ"),
            Text(stringsPart, "B10", "Статья затрат"),
            Text(stringsPart, "C10", "Стены"),
            Text(stringsPart, "D10", "07.01.01.01"),
            Text(stringsPart, "E10", "Описание из второй строки"),
            Bool("F10", true)));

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
