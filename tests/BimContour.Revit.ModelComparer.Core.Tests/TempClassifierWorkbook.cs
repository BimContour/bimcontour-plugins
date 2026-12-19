using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     A classifier workbook written by OpenXml for one test and deleted afterwards: the header row names the
///     five service columns and the parameter columns, the data rows cover two codes, a value pair
///     whose checkbox lives in the value column, the rooms block without a code and a row without a
///     category. No fixture file is checked in: the workbook holds no production or user data.
/// </summary>
internal sealed class TempClassifierWorkbook : IDisposable
{
    private TempClassifierWorkbook(string path) => Path = path;

    public string Path { get; }

    public static TempClassifierWorkbook Create()
    {
        var path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), $"classifier-{Guid.NewGuid():N}.xlsx");

        Write(path);
        return new TempClassifierWorkbook(path);
    }

    public void Dispose()
    {
        if (File.Exists(Path)) File.Delete(Path);
    }

    private static void Write(string path)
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
            Text(stringsPart, "H1", "Demo_Номер этажа"),
            Text(stringsPart, "I1", "Demo_Тип помещения"),
            Text(stringsPart, "J1", "Demo_Тип помещения"),
            Text(stringsPart, "K1", "Demo_Назначение"),
            Text(stringsPart, "L1", "Demo_Назначение"),
            Text(stringsPart, "M1", "Объем"),
            Text(stringsPart, "N1", "Площадь"),
            Text(stringsPart, "O1", "Длина"),
            Text(stringsPart, "P1", "Высота")));

        // Code «12.03»: the four required parameters of the real table (see the parameter tests);
        // the computed Объем/Площадь are ticked here on purpose and must not become required.
        sheetData.AppendChild(Row(2,
            Text(stringsPart, "A2", "ПЧ"),
            Text(stringsPart, "B2", "Форшахта"),
            Text(stringsPart, "C2", "Стены"),
            Text(stringsPart, "D2", "12.03"),
            Text(stringsPart, "E2", "Стены наружные"),
            Bool("F2", true),
            Bool("G2", true),
            Bool("H2", true),
            Bool("I2", true),
            Bool("J2", false),
            Bool("K2", false),
            Bool("L2", false),
            Bool("M2", true),
            Bool("N2", true),
            Bool("O2", false),
            Bool("P2", false)));

        // The second row of the same code: a repeated checkbox, an empty description and the value
        // column of the «Demo_Тип помещения» pair holding the allowed value next to the tick.
        sheetData.AppendChild(Row(3,
            Text(stringsPart, "A3", "НЧ"),
            Text(stringsPart, "B3", "Форшахта"),
            Text(stringsPart, "C3", "Каркас несущий"),
            Text(stringsPart, "D3", "12.03"),
            Text(stringsPart, "E3", ""),
            Bool("F3", false),
            Bool("G3", false),
            Bool("H3", true),
            Bool("I3", true),
            Text(stringsPart, "J3", "Собственник (офис)"),
            Bool("K3", false),
            Text(stringsPart, "L3", "Собственник (офис)"),
            Bool("M3", false),
            Bool("N3", false),
            Bool("O3", true),
            Bool("P3", true)));

        // The rooms block: the code cell stores a checkbox, not a code.
        sheetData.AppendChild(Row(4,
            Text(stringsPart, "A4", "НЧ"),
            Text(stringsPart, "B4", "Помещения"),
            Text(stringsPart, "C4", "Помещения"),
            Bool("D4", true),
            Text(stringsPart, "E4", "Помещения"),
            Bool("F4", false),
            Bool("G4", false),
            Bool("H4", false),
            Bool("I4", false),
            Bool("J4", true),
            Bool("K4", false),
            Text(stringsPart, "L4", "Собственник (офис)"),
            Bool("M4", false),
            Bool("N4", false),
            Bool("O4", false),
            Bool("P4", false)));

        // Code «05.01.02»: the checkbox lives in the value column of the «Demo_Назначение» pair; the
        // text in the value column of «Demo_Тип помещения» is an allowed value, not a required mark.
        sheetData.AppendChild(Row(5,
            Text(stringsPart, "A5", "ПЧ"),
            Text(stringsPart, "B5", "Форшахта"),
            Text(stringsPart, "C5", "Стены"),
            Text(stringsPart, "D5", "05.01.02"),
            Text(stringsPart, "E5", "Форшахта"),
            Bool("F5", true),
            Bool("G5", false),
            Bool("H5", false),
            Bool("I5", false),
            Text(stringsPart, "J5", "Собственник (офис)"),
            Bool("K5", false),
            Bool("L5", true),
            Bool("M5", false),
            Bool("N5", false),
            Bool("O5", false),
            Bool("P5", false)));

        // A row without a category: skipped with a warning.
        sheetData.AppendChild(Row(6,
            Text(stringsPart, "A6", "НЧ"),
            Text(stringsPart, "D6", "05.01.03"),
            Bool("F6", true)));

        // A text «TRUE» in the code cell: read as a checkbox, so the row has no code.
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
