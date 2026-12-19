using BimContour.Revit.FilterAssigner.Core.Definitions;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>
///     A display wrapper over an assignment result row, adding the name of the preset that produced
///     it and a localized status label for the results grid.
/// </summary>
public sealed class AssignmentResultRowViewModel
{
    public AssignmentResultRowViewModel(AssignmentResultRow row, string presetName)
    {
        PresetName = presetName;
        ElementId = row.ElementId;
        Category = row.Category;
        ElementName = row.ElementName;
        ParameterName = row.ParameterName;
        StatusText = StatusLabel(row.Status);
        Reason = row.Reason ?? string.Empty;
    }

    /// <summary>The preset of the run the row belongs to; every row of a run carries its own preset.</summary>
    public string PresetName { get; }

    /// <summary>The Revit id of the element the value was written to (or attempted).</summary>
    public long ElementId { get; }

    public string Category { get; }

    public string ElementName { get; }

    public string ParameterName { get; }

    public string StatusText { get; }

    /// <summary>The reason the row was skipped or failed, shown as the status tooltip.</summary>
    public string Reason { get; }

    private static string StatusLabel(AssignmentStatus status) => status switch
    {
        AssignmentStatus.Applied => "Записано",
        AssignmentStatus.Converted => "Преобразовано",
        AssignmentStatus.Unchanged => "Без изменений",
        AssignmentStatus.WrittenToType => "Записано в тип",
        AssignmentStatus.MissingParameter => "Нет параметра",
        AssignmentStatus.ReadOnly => "Только чтение",
        AssignmentStatus.Failed => "Ошибка",
        _ => status.ToString()
    };
}
