using System.Collections.Generic;
using System.Windows.Media;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.ViewModels;

/// <summary>
///     One row of the «Расчёт» table: a catalog position and, after a run, its value, status, applied
///     method and calculation trace. Before the first run the table is empty; after it, every one of
///     the catalog positions has a row, including the positions marked «Не реализовано». The row also
///     carries the floors whose contours can be demonstrated in the model.
/// </summary>
public sealed class TepPositionRowViewModel
{
    private static readonly Brush CalculatedBrush = CreateBrush(0x10, 0x7C, 0x10);
    private static readonly Brush WarningBrush = CreateBrush(0xB2, 0x6A, 0x00);
    private static readonly Brush NoDataBrush = CreateBrush(0x61, 0x61, 0x61);
    private static readonly Brush NotImplementedBrush = CreateBrush(0x15, 0x65, 0xC0);
    private static readonly Brush ErrorBrush = CreateBrush(0xC6, 0x28, 0x28);

    /// <summary>Creates the row of a calculated (or not calculated) position.</summary>
    /// <param name="result">The position result produced by the calculator.</param>
    /// <param name="registry">
    ///     The method registry that resolves the rule description of the applied method; optional,
    ///     so a row can be built without a registry (the description falls back to the method name).
    /// </param>
    public TepPositionRowViewModel(TepPositionResult result, TepMethodRegistry? registry = null)
    {
        if (result is null) throw new ArgumentNullException(nameof(result));

        Position = result.Position;
        Number = result.Position.Order;
        Title = result.Position.Title;
        Group = result.Position.Group;
        UnitText = TepUnitText.Short(result.Position.Unit);
        Value = result.Result.Value;
        ValueText = result.ValueText;
        Status = result.Result.Status;
        StatusText = result.StatusText;
        MethodDisplayName = result.MethodDisplayName;
        MethodDescription = ResolveMethodDescription(result, registry);
        Note = result.Result.Note ?? string.Empty;
        StatusBrush = BrushFor(result.Result.Status);
        TraceText = TepTraceText.Format(result);
        DemonstrableFloors = result.Result.DemonstrableFloors;
        HasDemonstrableContour = DemonstrableFloors.Count > 0;
    }

    /// <summary>The catalog position behind the row.</summary>
    public TepPosition Position { get; }

    /// <summary>The catalog order («№» column); numeric, so the table sorts it as a number.</summary>
    public int Number { get; }

    /// <summary>The position title.</summary>
    public string Title { get; }

    /// <summary>The position group: areas, perimeters, floors, heights, surfaces and volumes, parking.</summary>
    public string Group { get; }

    /// <summary>The short unit label: «м²», «м³», «м», «шт».</summary>
    public string UnitText { get; }

    /// <summary>The value in the position unit; <see langword="null" /> when the position is not calculated.</summary>
    public double? Value { get; }

    /// <summary>The formatted value («—» when not calculated).</summary>
    public string ValueText { get; }

    /// <summary>The calculation status.</summary>
    public TepResultStatus Status { get; }

    /// <summary>The status label: «Посчитано», «Нет данных», «Не реализовано», «Ошибка», «Предупреждение».</summary>
    public string StatusText { get; }

    /// <summary>The display name of the applied calculation method.</summary>
    public string MethodDisplayName { get; }

    /// <summary>The rule description of the applied calculation method; the method name when unknown.</summary>
    public string MethodDescription { get; }

    /// <summary>
    ///     The floors whose computed contours can be shown in the model as temporary check floors;
    ///     empty when the position is not geometric or its contour was not built.
    /// </summary>
    public IReadOnlyList<int> DemonstrableFloors { get; }

    /// <summary>Whether the row has a computed floor contour to show in the model.</summary>
    public bool HasDemonstrableContour { get; }

    /// <summary>The note of the method: why the value is missing or what the warning means.</summary>
    public string Note { get; }

    /// <summary>The status colour, bound by the status column.</summary>
    public Brush StatusBrush { get; }

    /// <summary>The formatted calculation trace shown for the selected row.</summary>
    public string TraceText { get; }

    private static string ResolveMethodDescription(TepPositionResult result, TepMethodRegistry? registry)
    {
        string description = registry?.Find(result.Position.Id, result.MethodId)?.Description ?? string.Empty;
        return description.Length == 0 ? result.MethodDisplayName : description;
    }

    private static Brush BrushFor(TepResultStatus status) => status switch
    {
        TepResultStatus.Calculated => CalculatedBrush,
        TepResultStatus.Warning => WarningBrush,
        TepResultStatus.NotImplemented => NotImplementedBrush,
        TepResultStatus.Error => ErrorBrush,
        _ => NoDataBrush
    };

    private static Brush CreateBrush(byte red, byte green, byte blue)
    {
        // Qualified: Autodesk.Revit.DB.Color comes in through the global usings and would clash.
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
