namespace BimContour.Revit.ElementArea.Models;

/// <summary>
///     The result of one run of the area calculation: the per-element rows plus the totals the
///     window shows in the plaque and the summary line.
/// </summary>
public sealed class AreaCalculation
{
    /// <summary>Creates the calculation result.</summary>
    /// <param name="rows">The per-element rows, ordered by element id.</param>
    /// <param name="totalAreaSquareMeters">The sum of the row areas in square meters.</param>
    /// <param name="elementsWithoutGeometry">How many counted elements had no readable geometry.</param>
    /// <param name="selectionOnly">Whether the run counted the model selection instead of the cladding filter.</param>
    public AreaCalculation(
        IReadOnlyList<AreaRow> rows,
        double totalAreaSquareMeters,
        int elementsWithoutGeometry,
        bool selectionOnly)
    {
        Rows = rows ?? throw new ArgumentNullException(nameof(rows));
        TotalAreaSquareMeters = totalAreaSquareMeters;
        ElementsWithoutGeometry = elementsWithoutGeometry;
        SelectionOnly = selectionOnly;
    }

    /// <summary>The per-element rows, ordered by element id.</summary>
    public IReadOnlyList<AreaRow> Rows { get; }

    /// <summary>The sum of the row areas in square meters.</summary>
    public double TotalAreaSquareMeters { get; }

    /// <summary>How many counted elements had no readable geometry — their area is zero.</summary>
    public int ElementsWithoutGeometry { get; }

    /// <summary>Whether the run counted the model selection instead of the cladding filter.</summary>
    public bool SelectionOnly { get; }
}
