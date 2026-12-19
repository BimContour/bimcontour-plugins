using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.ParameterValidator.Core.Classification;

/// <summary>
///     The parsed classifier table («Таблица по заполнению BIM-модели»): the position rows and the
///     non-blocking warnings collected while reading the workbook.
/// </summary>
public sealed class ClassifierTable
{
    /// <summary>
    ///     Creates the table.
    /// </summary>
    /// <param name="sheetName">The worksheet the rows were read from.</param>
    /// <param name="rows">The position rows in their workbook order.</param>
    /// <param name="warnings">Non-blocking reading warnings, e.g. skipped rows without a category.</param>
    public ClassifierTable(string sheetName, IReadOnlyList<ClassifierRow> rows, IReadOnlyList<string> warnings)
    {
        SheetName = string.IsNullOrWhiteSpace(sheetName) ? "Общая" : sheetName.Trim();
        Rows = rows?.ToList() ?? throw new ArgumentNullException(nameof(rows));
        Warnings = warnings?.ToList() ?? throw new ArgumentNullException(nameof(warnings));
    }

    /// <summary>
    ///     The worksheet name the rows were read from.
    /// </summary>
    public string SheetName { get; }

    /// <summary>
    ///     The position rows in their workbook order.
    /// </summary>
    public IReadOnlyList<ClassifierRow> Rows { get; }

    /// <summary>
    ///     Non-blocking reading warnings: rows that were skipped and why.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; }
}
