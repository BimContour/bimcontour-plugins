using BimContour.Revit.ParameterValidator.Core.Classification;
using BimContour.Revit.ParameterValidator.Core.Validation;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace BimContour.Revit.ParameterValidator.Core.Tests;

/// <summary>
///     Reads a fixture workbook written with OpenXml and feeds it to the rule builder: the copied classifier table
///     reader and the validation domain work together end to end.
/// </summary>
public sealed class ClassifierTableReaderSmokeTests
{
    [Test]
    public async Task ReadAndBuild_TypicalWorkbook_DerivesRules()
    {
        var path = Path.Combine(Path.GetTempPath(), $"classifier-{Guid.NewGuid():N}.xlsx");
        try
        {
            WriteWorkbook(path);

            var table = new ClassifierTableReader().Read(path);
            var rules = ValidationRuleSetBuilder.Build(table);

            await Assert.That(table.Rows.Count).IsEqualTo(2);
            await Assert.That(table.Rows[0].Code).IsEqualTo("05.01.02");
            await Assert.That(table.Rows[0].CategoryName).IsEqualTo("Стены");
            await Assert.That(table.Rows[1].Code).IsNull();

            await Assert.That(rules.ValidCodes.Contains("05.01.02")).IsTrue();
            await Assert.That(rules.ValidCodes.Count).IsEqualTo(1);

            var required = rules.GetRequiredParameters("05.01.02", new[] { "Стены" });
            await Assert.That(required.Contains("Demo_Тип помещения")).IsTrue();
            await Assert.That(required.Contains("Объем")).IsFalse();

            var values = rules.ValidValues["Demo_Тип помещения"];
            await Assert.That(values.Contains("Собственник (офис)")).IsTrue();
            await Assert.That(values.Contains("Кладовая")).IsTrue();
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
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
            Text(stringsPart, "F1", "Demo_Тип помещения"),
            Text(stringsPart, "G1", "Demo_Тип помещения"),
            Text(stringsPart, "H1", "Объем")));
        sheetData.AppendChild(Row(2,
            Text(stringsPart, "A2", "ПЧ"),
            Text(stringsPart, "B2", "Форшахта"),
            Text(stringsPart, "C2", "Стены"),
            Text(stringsPart, "D2", "05.01.02"),
            Text(stringsPart, "E2", "Форшахта"),
            Bool("F2", true),
            Text(stringsPart, "G2", "Собственник (офис)"),
            Bool("H2", true)));
        sheetData.AppendChild(Row(3,
            Text(stringsPart, "A3", "НЧ"),
            Text(stringsPart, "B3", "Помещения"),
            Text(stringsPart, "C3", "Помещения"),
            Bool("D3", true),
            Bool("F3", true),
            Text(stringsPart, "G3", "Кладовая"),
            Bool("H3", false)));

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
