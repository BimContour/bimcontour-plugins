using System.Linq;
using BimContour.Revit.CodeSchedules.Core.Schedules;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     Represents one table row of the «Спецификации кодов» tab: the schedule the position produces, its
///     selection checkbox and the outcome of the last creation run.
/// </summary>
public sealed partial class PositionRowViewModel : ObservableObject
{
    /// <summary>
    ///     Creates the row from a built spec.
    /// </summary>
    public PositionRowViewModel(ScheduleSpec spec)
    {
        Code = spec.Code ?? "—";
        Name = spec.Name;
        Categories = string.Join(", ", spec.CategoryNames);
        Fields = string.Join(", ", spec.FieldNames);
        ToolTip = string.Join(" ", spec.Warnings);
    }

    /// <summary>
    ///     The classifier code, or «—» for positions without a code.
    /// </summary>
    public string Code { get; }

    /// <summary>
    ///     The schedule name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    ///     The Revit categories the schedule spans.
    /// </summary>
    public string Categories { get; }

    /// <summary>
    ///     The parameter fields the schedule shows.
    /// </summary>
    public string Fields { get; }

    /// <summary>
    ///     Non-blocking notes about the position (e.g. differing descriptions).
    /// </summary>
    public string ToolTip { get; }

    /// <summary>
    ///     Whether the schedule is included in the next creation run.
    /// </summary>
    [ObservableProperty] private bool _isSelected = true;

    /// <summary>
    ///     The outcome of the last run: «Создана», «Пропущена», «Ошибка».
    /// </summary>
    [ObservableProperty] private string _status = "—";

    /// <summary>
    ///     The detail behind the last outcome: skipped fields, missing categories or the error.
    /// </summary>
    [ObservableProperty] private string _statusDetail = string.Empty;
}
