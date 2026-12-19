using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BimContour.Revit.AssignerClass.Core.Definitions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace BimContour.Revit.AssignerClass.Core.Import;

/// <summary>
///     Builds a classifier code set from the classifier table («Таблица по заполнению BIM-модели») — the
///     workbook CodeSchedules reads. The first row containing the «Код по классификатору» cell is
///     the header; every following row with a text code becomes a <see cref="CodeEntry" /> with the
///     «Описание по классификатору» cell as its title. Rows without a text code (the rooms block
///     stores checkboxes there) are skipped, and duplicate codes merge into a single entry.
///     The cell-reading helpers mirror CodeSchedules' ClassifierTableReader — keep in sync.
/// </summary>
public sealed class ClassifierWorkbookReader
{
    private const string CodeHeader = "Код по классификатору";
    private const string DescriptionHeader = "Описание по классификатору";

    private static readonly HashSet<string> CheckboxTokens =
        new(StringComparer.OrdinalIgnoreCase) { "TRUE", "1", "ДА", "ИСТИНА", "FALSE", "0", "НЕТ", "ЛОЖЬ" };

    /// <summary>
    ///     Reads the first worksheet of the workbook and returns the unique classifier codes in
    ///     their workbook order.
    /// </summary>
    /// <param name="filePath">The path to the .xlsx workbook.</param>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    /// <exception cref="InvalidDataException">
    ///     The file is not a workbook, has no worksheets, or has no header row with the
    ///     <c>«Код по классификатору»</c> column.
    /// </exception>
    public IReadOnlyList<CodeEntry> Read(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Путь к файлу таблицы не задан.", nameof(filePath));

        // The stream is owned by this method: the package may or may not close a caller-provided
        // stream, and a leaked handle would lock the workbook on disk. Shared read access keeps
        // the table readable while it is open in Excel.
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (!IsZipArchive(stream))
            throw new InvalidDataException("Файл не является книгой Excel (.xlsx).");

        stream.Position = 0;
        try
        {
            using var document = SpreadsheetDocument.Open(stream, false);
            return ParseWorkbook(document);
        }
        catch (OpenXmlPackageException exception)
        {
            throw new InvalidDataException("Файл не является книгой Excel (.xlsx).", exception);
        }
        catch (IOException exception)
        {
            throw new IOException($"Не удалось открыть файл таблицы: {exception.Message}", exception);
        }
    }

    private static bool IsZipArchive(Stream stream)
    {
        var magic = new byte[4];
        return stream.Read(magic, 0, magic.Length) == magic.Length
            && magic[0] == 'P'
            && magic[1] == 'K'
            && magic[2] is 3 or 5 or 7
            && magic[3] is 4 or 6 or 8;
    }

    private static IReadOnlyList<CodeEntry> ParseWorkbook(SpreadsheetDocument document)
    {
        var workbookPart = document.WorkbookPart
            ?? throw new InvalidDataException("В книге нет листов.");

        var sheet = workbookPart.Workbook.GetFirstChild<Sheets>()?.Elements<Sheet>().FirstOrDefault()
            ?? throw new InvalidDataException("В книге нет листов.");
        var worksheetPart = (WorksheetPart?)workbookPart.GetPartById(sheet.Id!)
            ?? throw new InvalidDataException("Лист книги не найден.");
        var sheetData = worksheetPart.Worksheet.GetFirstChild<SheetData>()
            ?? throw new InvalidDataException("Лист книги пуст.");

        return Parse(sheetData, ReadSharedStrings(workbookPart));
    }

    private static List<string> ReadSharedStrings(WorkbookPart workbookPart)
    {
        var stringTablePart = workbookPart.SharedStringTablePart;
        return stringTablePart is null
            ? new List<string>()
            : stringTablePart.SharedStringTable.Elements<SharedStringItem>()
                .Select(item => item.InnerText)
                .ToList();
    }

    private static IReadOnlyList<CodeEntry> Parse(SheetData sheetData, IReadOnlyList<string> sharedStrings)
    {
        var header = FindHeaderRow(sheetData, sharedStrings);
        var columns = ReadHeaderColumns(header, sharedStrings);

        var entries = new List<CodeEntry>();
        var indexByCode = new Dictionary<string, int>(StringComparer.Ordinal);

        var afterHeader = false;
        foreach (var row in sheetData.Elements<Row>())
        {
            if (!afterHeader)
            {
                afterHeader = ReferenceEquals(row, header);
                continue;
            }

            var cells = ParseCells(row);
            var code = CodeText(Cell(cells, columns.CodeIndex), sharedStrings);
            if (code is null) continue;

            var titleText = CellText(Cell(cells, columns.DescriptionIndex), sharedStrings).Trim();
            var title = titleText.Length == 0 ? null : titleText;

            if (indexByCode.TryGetValue(code, out var entryIndex))
            {
                entries[entryIndex] = MergeDuplicate(entries[entryIndex], title);
                continue;
            }

            indexByCode.Add(code, entries.Count);
            entries.Add(new CodeEntry(code, title));
        }

        return entries;
    }

    /// <summary>
    ///     Merges a duplicate-code row into its entry: a missing description is completed from the
    ///     later row.
    /// </summary>
    private static CodeEntry MergeDuplicate(CodeEntry existing, string? title)
    {
        return new CodeEntry(
            existing.Code,
            existing.Title is null && title is not null ? title : existing.Title);
    }

    private static Row FindHeaderRow(SheetData sheetData, IReadOnlyList<string> sharedStrings)
    {
        foreach (var row in sheetData.Elements<Row>())
        {
            var cells = ParseCells(row);
            if (cells.Values.Any(cell =>
                    string.Equals(CellText(cell, sharedStrings).Trim(), CodeHeader, StringComparison.OrdinalIgnoreCase)))
                return row;
        }

        throw new InvalidDataException(
            $"В книге не найдена строка заголовков с колонкой «{CodeHeader}».");
    }

    private static HeaderColumns ReadHeaderColumns(Row header, IReadOnlyList<string> sharedStrings)
    {
        var cells = ParseCells(header);
        var named = cells
            .Select(pair => (Index: pair.Key, Name: CellText(pair.Value, sharedStrings).Trim()))
            .Where(item => item.Name.Length > 0)
            .OrderBy(item => item.Index)
            .ToList();

        return new HeaderColumns(
            IndexOf(named, CodeHeader),
            IndexOf(named, DescriptionHeader));
    }

    private static int IndexOf(IEnumerable<(int Index, string Name)> columns, string name)
        => columns
            .Where(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
            .Select(item => item.Index)
            .DefaultIfEmpty(-1)
            .First();

    private static string? CodeText(ParsedCell? cell, IReadOnlyList<string> sharedStrings)
    {
        if (cell is null || cell.DataType == CellValues.Boolean) return null;

        var text = CellText(cell, sharedStrings).Trim();
        return text.Length == 0 || CheckboxTokens.Contains(text) ? null : text;
    }

    private static string CellText(
        IReadOnlyDictionary<int, ParsedCell> cells, int columnIndex, IReadOnlyList<string> sharedStrings)
        => CellText(Cell(cells, columnIndex), sharedStrings);

    private static string CellText(ParsedCell? cell, IReadOnlyList<string> sharedStrings)
    {
        if (cell is null) return string.Empty;

        switch (cell.DataType)
        {
            case CellValues.SharedString:
                return int.TryParse(cell.RawValue, out var index) && index >= 0 && index < sharedStrings.Count
                    ? sharedStrings[index]
                    : string.Empty;
            default:
                return cell.RawValue;
        }
    }

    private static ParsedCell? Cell(IReadOnlyDictionary<int, ParsedCell> cells, int columnIndex)
        => cells.TryGetValue(columnIndex, out var cell) ? cell : null;

    private static Dictionary<int, ParsedCell> ParseCells(Row row)
    {
        var cells = new Dictionary<int, ParsedCell>();
        var nextColumnIndex = 0;

        foreach (var cell in row.Elements<Cell>())
        {
            var columnIndex = ColumnIndex(cell.CellReference?.Value) ?? nextColumnIndex;
            nextColumnIndex = columnIndex + 1;

            var dataType = cell.DataType?.Value ?? CellValues.Number;
            var rawValue = dataType == CellValues.InlineString
                ? cell.InlineString?.InnerText ?? string.Empty
                : cell.CellValue?.InnerText ?? string.Empty;

            cells[columnIndex] = new ParsedCell(dataType, rawValue);
        }

        return cells;
    }

    private static int? ColumnIndex(string? reference)
    {
        if (string.IsNullOrEmpty(reference)) return null;

        var index = 0;
        foreach (var character in reference!)
        {
            if (!char.IsLetter(character)) break;

            index = index * 26 + (char.ToUpperInvariant(character) - 'A' + 1);
        }

        return index - 1;
    }

    private sealed class ParsedCell
    {
        public ParsedCell(CellValues dataType, string rawValue)
        {
            DataType = dataType;
            RawValue = rawValue;
        }

        public CellValues DataType { get; }

        public string RawValue { get; }
    }

    private sealed class HeaderColumns
    {
        public HeaderColumns(int codeIndex, int descriptionIndex)
        {
            CodeIndex = codeIndex;
            DescriptionIndex = descriptionIndex;
        }

        public int CodeIndex { get; }

        /// <summary>The description column, or -1 when the table has none.</summary>
        public int DescriptionIndex { get; }
    }
}
