using System;
using BimContour.Revit.SmartContour.Core.Results;

namespace BimContour.Revit.SmartContour.Core.Dimensions;

/// <summary>
///     One row of the dimension chain results: the plan counters, the line geometry and the
///     outcome of the Revit dimension creation.
/// </summary>
public sealed class DimensionChainRow
{
    /// <summary>Creates a row.</summary>
    public DimensionChainRow(
        int number,
        int sideCount,
        int tickCount,
        double lineLengthMillimeters,
        string highestPointText,
        string statusLabel,
        string dimensionIdText,
        string note)
    {
        Number = number;
        SideCount = sideCount;
        TickCount = tickCount;
        LineLengthMillimeters = lineLengthMillimeters;
        HighestPointText = highestPointText ?? throw new ArgumentNullException(nameof(highestPointText));
        StatusLabel = statusLabel ?? throw new ArgumentNullException(nameof(statusLabel));
        DimensionIdText = dimensionIdText ?? throw new ArgumentNullException(nameof(dimensionIdText));
        Note = note ?? throw new ArgumentNullException(nameof(note));
    }

    /// <summary>The sequential row number, starting at one.</summary>
    public int Number { get; }

    /// <summary>The number of source contour sides in the chain.</summary>
    public int SideCount { get; }

    /// <summary>The number of ticks on the chain line.</summary>
    public int TickCount { get; }

    /// <summary>The chain line length, mm.</summary>
    public double LineLengthMillimeters { get; }

    /// <summary>The highest contour point as «X; Y», mm.</summary>
    public string HighestPointText { get; }

    /// <summary>«Создан» or «Пропущен».</summary>
    public string StatusLabel { get; }

    /// <summary>The created dimension id, or a dash.</summary>
    public string DimensionIdText { get; }

    /// <summary>The skip reason or an empty string.</summary>
    public string Note { get; }

    /// <summary>The line length formatted for the table, mm.</summary>
    public string LengthText => ContourText.FormatLength(LineLengthMillimeters);
}
