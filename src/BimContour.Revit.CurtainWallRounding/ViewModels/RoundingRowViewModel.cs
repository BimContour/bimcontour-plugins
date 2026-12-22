using System;
using System.Globalization;
using System.Windows.Media;
using BimContour.Revit.CurtainWallRounding.Localization;
using BimContour.Revit.CurtainWallRounding.Models;

namespace BimContour.Revit.CurtainWallRounding.ViewModels;

/// <summary>
///     One row of the «Результаты» table: the wall identity, its lengths before and after rounding,
///     the status and its colour. The view model is a read-only projection of a
///     <see cref="RoundingRow" />, recreated after the rounding run.
/// </summary>
public sealed class RoundingRowViewModel
{
    private static readonly Brush PlannedBrush = CreateBrush(0x15, 0x65, 0xC0);
    private static readonly Brush RoundedBrush = CreateBrush(0x10, 0x7C, 0x10);
    private static readonly Brush NeutralBrush = CreateBrush(0x61, 0x61, 0x61);
    private static readonly Brush ProblemBrush = CreateBrush(0xC6, 0x28, 0x28);

    /// <summary>Creates the row view model.</summary>
    /// <param name="row">The row to display.</param>
    public RoundingRowViewModel(RoundingRow row) => Row = row ?? throw new ArgumentNullException(nameof(row));

    /// <summary>The underlying row.</summary>
    public RoundingRow Row { get; }

    /// <summary>The element id — the sort value of the id column.</summary>
    public long Id => Row.ElementId;

    /// <summary>The element id as text; the column filter matches the displayed text.</summary>
    public string IdText => Row.ElementId.ToString(CultureInfo.InvariantCulture);

    /// <summary>The base level name; a dash when it cannot be read.</summary>
    public string LevelName => string.IsNullOrWhiteSpace(Row.LevelName) ? "—" : Row.LevelName;

    /// <summary>The curtain wall type name; a dash when it cannot be read.</summary>
    public string TypeName => string.IsNullOrWhiteSpace(Row.TypeName) ? "—" : Row.TypeName;

    /// <summary>The length before rounding, in millimetres; sort value of the column.</summary>
    public double OriginalLength => Row.OriginalLengthMillimeters;

    /// <summary>The formatted length before rounding.</summary>
    public string OriginalLengthText => FormatLength(Row.OriginalLengthMillimeters);

    /// <summary>The target length, in millimetres; sort value of the column.</summary>
    public double TargetLength => Row.TargetLengthMillimeters;

    /// <summary>The formatted target length.</summary>
    public string TargetLengthText => FormatLength(Row.TargetLengthMillimeters);

    /// <summary>The signed change of the length, in millimetres; sort value of the column.</summary>
    public double DeltaLength => Row.DeltaMillimeters;

    /// <summary>The formatted signed change of the length.</summary>
    public string DeltaLengthText
    {
        get
        {
            var delta = Row.DeltaMillimeters;
            if (Math.Abs(delta) < 0.0005d) return "0";
            var text = Math.Abs(delta).ToString("0.##", CultureInfo.CurrentCulture);
            return delta > 0 ? "+" + text : "-" + text;
        }
    }

    /// <summary>The localized row status.</summary>
    public string StatusText => CurtainWallRoundingText.StatusLabel(Row.Status);

    /// <summary>The status colour bound by the status column.</summary>
    public Brush StatusBrush => Row.Status switch
    {
        RoundingRowStatus.Planned => PlannedBrush,
        RoundingRowStatus.Rounded => RoundedBrush,
        RoundingRowStatus.Error => ProblemBrush,
        RoundingRowStatus.WorksetNotEditable => ProblemBrush,
        RoundingRowStatus.NotFound => ProblemBrush,
        _ => NeutralBrush
    };

    /// <summary>The explanation of a skip or an error; empty otherwise.</summary>
    public string Detail => Row.Detail;

    private static string FormatLength(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return "—";
        return value.ToString("0.##", CultureInfo.CurrentCulture);
    }

    private static Brush CreateBrush(byte red, byte green, byte blue)
    {
        // Qualified: Autodesk.Revit.DB.Color comes in through the global usings and would clash.
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
