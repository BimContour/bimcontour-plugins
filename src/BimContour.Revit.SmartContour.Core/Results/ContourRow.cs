using System;

namespace BimContour.Revit.SmartContour.Core.Results;

/// <summary>
///     One row of the results table: a merged contour line with its role, length, endpoints and the
///     source elements. The formatted strings are produced in the domain, so the wording is unit
///     tested once and the view model only feeds the table.
/// </summary>
public sealed class ContourRow
{
    /// <summary>Creates a row.</summary>
    public ContourRow(
        int number,
        ContourRowKind kind,
        double lengthMillimeters,
        string startText,
        string endText,
        string ownerText,
        string note)
    {
        Number = number;
        Kind = kind;
        LengthMillimeters = lengthMillimeters;
        StartText = startText ?? throw new ArgumentNullException(nameof(startText));
        EndText = endText ?? throw new ArgumentNullException(nameof(endText));
        OwnerText = ownerText ?? throw new ArgumentNullException(nameof(ownerText));
        Note = note ?? throw new ArgumentNullException(nameof(note));
    }

    /// <summary>The sequential row number, starting at one.</summary>
    public int Number { get; }

    /// <summary>The role of the line.</summary>
    public ContourRowKind Kind { get; }

    /// <summary>The line length, mm.</summary>
    public double LengthMillimeters { get; }

    /// <summary>The start point as «X; Y», mm.</summary>
    public string StartText { get; }

    /// <summary>The end point as «X; Y», mm.</summary>
    public string EndText { get; }

    /// <summary>The source element ids, comma-separated; «—» when the line has no owner.</summary>
    public string OwnerText { get; }

    /// <summary>A short note: the walk number or the chain role.</summary>
    public string Note { get; }

    /// <summary>The Russian label of the row kind.</summary>
    public string KindLabel => ContourText.KindLabel(Kind);

    /// <summary>The length formatted for the table, mm.</summary>
    public string LengthText => ContourText.FormatLength(LengthMillimeters);
}
