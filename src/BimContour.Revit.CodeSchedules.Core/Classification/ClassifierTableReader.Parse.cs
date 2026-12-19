using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Spreadsheet;

namespace BimContour.Revit.CodeSchedules.Core.Classification;

/// <summary>
///     The sheet parsing half of <see cref="ClassifierTableReader" />: the header row, the position rows
///     and the cell-level helpers.
/// </summary>
public sealed partial class ClassifierTableReader
{
    private static ClassifierTable Parse(string sheetName, SheetData sheetData, IReadOnlyList<string> sharedStrings)
    {
        var header = FindHeaderRow(sheetData, sharedStrings);
        var columns = ReadHeaderColumns(header, sharedStrings);

        var warnings = new List<string>();
        var rows = new List<ClassifierRow>();

        var afterHeader = false;
        foreach (var row in sheetData.Elements<Row>())
        {
            var cells = ParseCells(row);
            if (!afterHeader)
            {
                afterHeader = ReferenceEquals(row, header);
                continue;
            }

            var rowNumber = (int)(row.RowIndex?.Value ?? 0);
            var category = CellText(cells, columns.CategoryIndex, sharedStrings).Trim();
            var codeCell = Cell(cells, columns.CodeIndex);
            var codeText = codeCell is null ? string.Empty : CellText(codeCell, sharedStrings).Trim();
            var code = codeCell is not null && codeCell.DataType == CellValues.Boolean || IsCheckboxToken(codeText)
                ? null
                : codeText;

            var hasContent = category.Length > 0 || code?.Length > 0 ||
                columns.Parameters.Any(column => CellText(cells, column.ColumnIndex, sharedStrings).Trim().Length > 0);
            if (!hasContent) continue;

            if (category.Length == 0)
            {
                warnings.Add($"Строка {rowNumber} пропущена: не заполнена «Категория Revit».");
                continue;
            }

            rows.Add(new ClassifierRow(
                CellText(cells, columns.LevelIndex, sharedStrings),
                CellText(cells, columns.CostItemIndex, sharedStrings),
                category,
                code,
                CellText(cells, columns.DescriptionIndex, sharedStrings),
                columns.Parameters.Select(column => FieldState(cells, column, sharedStrings)).ToList()));
        }

        return new ClassifierTable(sheetName, rows, warnings);
    }

    private static Row FindHeaderRow(SheetData sheetData, IReadOnlyList<string> sharedStrings)
    {
        foreach (var row in sheetData.Elements<Row>())
        {
            var cells = ParseCells(row);
            if (cells.Values.Any(cell =>
                    string.Equals(CellText(cell, sharedStrings)?.Trim(), CodeHeader, StringComparison.OrdinalIgnoreCase)))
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

        var category = IndexOf(named, "Категория Revit");
        if (category < 0)
            throw new InvalidDataException("В строке заголовков не найдена колонка «Категория Revit».");

        var parameters = named
            .Where(item => !KnownHeaders.Any(known =>
                string.Equals(known, item.Name, StringComparison.OrdinalIgnoreCase)))
            .Select(item => new ParameterColumn(item.Name, item.Index, null))
            .ToList();

        // Adjacent columns with the same header form a (checkbox, value) pair.
        for (var i = 0; i < parameters.Count - 1; i++)
        {
            if (!string.Equals(parameters[i].Name, parameters[i + 1].Name, StringComparison.OrdinalIgnoreCase))
                continue;

            parameters[i] = new ParameterColumn(
                parameters[i].Name, parameters[i].ColumnIndex, parameters[i + 1].ColumnIndex);
            parameters.RemoveAt(i + 1);
        }

        return new HeaderColumns(
            IndexOf(named, "Уровень"),
            IndexOf(named, "Статья затрат BIM"),
            category,
            IndexOf(named, CodeHeader),
            IndexOf(named, "Описание по классификатору"),
            parameters);
    }

    private static int IndexOf(IEnumerable<(int Index, string Name)> columns, string name)
        => columns
            .Where(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
            .Select(item => item.Index)
            .DefaultIfEmpty(-1)
            .First();

    private static ClassifierFieldState FieldState(
        IReadOnlyDictionary<int, ParsedCell> cells, ParameterColumn column, IReadOnlyList<string> sharedStrings)
    {
        var first = Cell(cells, column.ColumnIndex);
        var firstText = first is null ? string.Empty : CellText(first, sharedStrings).Trim();

        if (column.ValueColumnIndex is null)
            return new ClassifierFieldState(column.Name, ParseCheckbox(first, sharedStrings) ?? false, ValueOf(firstText));

        var second = Cell(cells, column.ValueColumnIndex.Value);
        var secondText = second is null ? string.Empty : CellText(second, sharedStrings).Trim();

        var value = firstText.Length > 0 && !IsCheckboxToken(firstText) ? firstText : null;
        if (value is null && secondText.Length > 0 && !IsCheckboxToken(secondText)) value = secondText;

        var firstCheck = ParseCheckbox(first, sharedStrings);
        var secondCheck = ParseCheckbox(second, sharedStrings);

        return new ClassifierFieldState(
            column.Name,
            firstCheck == true || secondCheck == true,
            string.IsNullOrEmpty(value) ? null : value,
            isPaired: true);
    }

    private static string? ValueOf(string text)
    {
        var value = IsCheckboxToken(text) ? null : text;
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static bool? ParseCheckbox(ParsedCell? cell, IReadOnlyList<string> sharedStrings)
    {
        if (cell is null) return null;
        if (cell.DataType == CellValues.Boolean) return cell.RawValue == "1";

        var text = CellText(cell, sharedStrings).Trim();
        if (TrueTokens.Contains(text)) return true;
        if (FalseTokens.Contains(text)) return false;
        return null;
    }

    private static bool IsCheckboxToken(string text)
        => TrueTokens.Contains(text) || FalseTokens.Contains(text);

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

    private sealed class ParameterColumn
    {
        public ParameterColumn(string name, int columnIndex, int? valueColumnIndex)
        {
            Name = name;
            ColumnIndex = columnIndex;
            ValueColumnIndex = valueColumnIndex;
        }

        public string Name { get; }

        public int ColumnIndex { get; }

        /// <summary>The column of the pair that stores the value, when the column is paired.</summary>
        public int? ValueColumnIndex { get; }
    }

    private sealed class HeaderColumns
    {
        public HeaderColumns(
            int levelIndex,
            int costItemIndex,
            int categoryIndex,
            int codeIndex,
            int descriptionIndex,
            IReadOnlyList<ParameterColumn> parameters)
        {
            LevelIndex = levelIndex;
            CostItemIndex = costItemIndex;
            CategoryIndex = categoryIndex;
            CodeIndex = codeIndex;
            DescriptionIndex = descriptionIndex;
            Parameters = parameters;
        }

        public int LevelIndex { get; }

        public int CostItemIndex { get; }

        public int CategoryIndex { get; }

        public int CodeIndex { get; }

        public int DescriptionIndex { get; }

        public IReadOnlyList<ParameterColumn> Parameters { get; }
    }
}
