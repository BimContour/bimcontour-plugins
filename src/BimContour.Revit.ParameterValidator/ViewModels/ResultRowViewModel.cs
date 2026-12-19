using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using BimContour.Revit.ParameterValidator.Core.Validation;
using ElementRecord = BimContour.Revit.ParameterValidator.Core.Validation.ElementRecord;

namespace BimContour.Revit.ParameterValidator.ViewModels;

/// <summary>
///     One row of the «Отчёт» table: the identifying fields of the element, the localized status with
///     its color and the found problems as one line.
/// </summary>
public sealed class ResultRowViewModel
{
    /// <summary>The label of a category name that is empty.</summary>
    public const string NoCategoryLabel = "(без категории)";

    public ResultRowViewModel(ElementRecord record)
    {
        Record = record;
    }

    /// <summary>The underlying record, used by the selection command.</summary>
    public ElementRecord Record { get; }

    public long ElementId => Record.ElementId;

    public string Id => Record.ElementId.ToString(CultureInfo.InvariantCulture);

    public ValidationStatus Status => Record.Status;

    public string StatusLabel => ElementStatusLabel.For(Record.Status);

    /// <summary>The status foreground, so the table row shows the outcome at a glance.</summary>
    public Brush StatusBrush => ElementStatusLabel.BrushFor(Record.Status);

    public string CategoryDisplay => CategoryLabel(Record.CategoryName);

    public string FamilyName => Record.FamilyName;

    public string TypeName => Record.TypeName;

    public string Name => Record.Name;

    public string Code => Record.Code ?? string.Empty;

    public string Problems => BuildProblems(Record);

    /// <summary>The category name for display: an empty name is shown as «(без категории)».</summary>
    public static string CategoryLabel(string? categoryName) =>
        string.IsNullOrWhiteSpace(categoryName) ? NoCategoryLabel : categoryName!;

    /// <summary>
    ///     The missing and invalid parameters as one line, e.g.
    ///     «Нет: Demo_А, Demo_Б; Невалидно: Demo_Тип помещения=«Гараж»».
    /// </summary>
    private static string BuildProblems(ElementRecord record)
    {
        var parts = new List<string>(2);
        if (record.MissingParameters.Count > 0)
            parts.Add("Нет: " + string.Join(", ", record.MissingParameters));

        if (record.InvalidValues.Count > 0)
        {
            var values = record.InvalidValues
                .Select(value => $"{value.ParameterName}=«{value.Value}»");
            parts.Add("Невалидно: " + string.Join(", ", values));
        }

        return string.Join("; ", parts);
    }
}
