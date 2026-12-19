using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace BimContour.Revit.ParameterValidator.Core.Classification;

/// <summary>
///     Reads the classifier table («Таблица по заполнению BIM-модели») from an .xlsx workbook: the header
///     row names the five service columns and the parameter columns, every data row becomes a
///     <see cref="ClassifierRow" />. Adjacent parameter columns with the same header form a value pair:
///     the checkbox of either column and the text value of either column are merged, so a table
///     edited by hand keeps its meaning regardless of which column of the pair holds the tick.
/// </summary>
public sealed partial class ClassifierTableReader
{
    private const string CodeHeader = "Код по классификатору";

    private static readonly string[] KnownHeaders =
    {
        "Уровень",
        "Статья затрат BIM",
        "Категория Revit",
        CodeHeader,
        "Описание по классификатору"
    };

    private static readonly HashSet<string> TrueTokens =
        new(StringComparer.OrdinalIgnoreCase) { "TRUE", "1", "ДА", "ИСТИНА" };

    private static readonly HashSet<string> FalseTokens =
        new(StringComparer.OrdinalIgnoreCase) { "FALSE", "0", "НЕТ", "ЛОЖЬ" };

    /// <summary>
    ///     Reads the first worksheet of the workbook into a <see cref="ClassifierTable" />.
    /// </summary>
    /// <param name="filePath">The path to the .xlsx workbook.</param>
    /// <returns>The parsed table.</returns>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    /// <exception cref="InvalidDataException">
    ///     The file is not a workbook, has no worksheets, or has no header row with the
    ///     <c>«Код по классификатору»</c> column.
    /// </exception>
    public ClassifierTable Read(string filePath)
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

    private static ClassifierTable ParseWorkbook(SpreadsheetDocument document)
    {
        var workbookPart = document.WorkbookPart
            ?? throw new InvalidDataException("В книге нет листов.");

        var sheet = workbookPart.Workbook.GetFirstChild<Sheets>()?.Elements<Sheet>().FirstOrDefault()
            ?? throw new InvalidDataException("В книге нет листов.");
        var worksheetPart = (WorksheetPart?)workbookPart.GetPartById(sheet.Id!)
            ?? throw new InvalidDataException("Лист книги не найден.");
        var sheetData = worksheetPart.Worksheet.GetFirstChild<SheetData>()
            ?? throw new InvalidDataException("Лист книги пуст.");

        var sharedStrings = ReadSharedStrings(workbookPart);
        return Parse(sheet.Name?.Value ?? "Общая", sheetData, sharedStrings);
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
}
