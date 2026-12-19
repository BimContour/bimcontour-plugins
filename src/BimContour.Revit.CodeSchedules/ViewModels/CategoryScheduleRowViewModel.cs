using BimContour.Revit.CodeSchedules.Core.Categories;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     One row of the «Спецификации категорий» table: the category schedule the row produces, its
///     selection checkbox and the outcome of the last creation run.
/// </summary>
public sealed partial class CategoryScheduleRowViewModel : ObservableObject
{
    /// <summary>
    ///     Creates the row from a built category spec.
    /// </summary>
    public CategoryScheduleRowViewModel(CategoryScheduleSpec spec, bool isSelected = true)
    {
        Spec = spec;
        _isSelected = isSelected;
        Fields = spec.FieldNames.Count == 0 ? "—" : string.Join(", ", spec.FieldNames);
        ToolTip = $"Строк в таблице: {spec.RowCount}, кодов: {spec.CodeCount}.";
    }

    /// <summary>
    ///     The category spec this row represents.
    /// </summary>
    public CategoryScheduleSpec Spec { get; }

    /// <summary>
    ///     The «Категория Revit» name the schedule is created for.
    /// </summary>
    public string Category => Spec.CategoryName;

    /// <summary>
    ///     The schedule name: the category name — the same name the «Открыть» button looks up.
    /// </summary>
    public string Name => Spec.Name;

    /// <summary>
    ///     The parameter fields of the schedule after the mandatory ones.
    /// </summary>
    public string Fields { get; }

    /// <summary>
    ///     The number of unique classifier codes the category's rows carry.
    /// </summary>
    public string Codes => Spec.CodeCount.ToString();

    /// <summary>
    ///     The row tooltip: how many table rows and codes the category aggregates.
    /// </summary>
    public string ToolTip { get; }

    /// <summary>
    ///     Whether the schedule is included in the next creation run.
    /// </summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>
    ///     The name the schedule was actually created with when the requested name was taken: the
    ///     numeric-suffix copy. Null until a creation run creates it under this row.
    /// </summary>
    [ObservableProperty] private string? _createdName;

    /// <summary>
    ///     The name «Открыть» looks the schedule up by: the created copy's name when known, the
    ///     requested category name otherwise.
    /// </summary>
    public string OpenName => CreatedName ?? Name;

    partial void OnCreatedNameChanged(string? value) => OnPropertyChanged(nameof(OpenName));

    /// <summary>
    ///     The outcome of the last run: «Создана», «Пропущена», «Ошибка».
    /// </summary>
    [ObservableProperty] private string _status = "—";

    /// <summary>
    ///     The detail behind the last outcome: skipped fields, the missing category or the error.
    /// </summary>
    [ObservableProperty] private string _statusDetail = string.Empty;
}
