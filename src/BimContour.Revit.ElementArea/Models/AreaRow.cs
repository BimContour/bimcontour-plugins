namespace BimContour.Revit.ElementArea.Models;

/// <summary>
///     The calculation result of one element: the identity the table shows, the resolved level, the
///     area of the element's faces in square meters and the state of the write parameter. The Revit
///     service fills the row; the write updates its status and current value in place; the table wraps
///     it into a read-only view model.
/// </summary>
public sealed class AreaRow
{
    /// <summary>Creates the row of one element.</summary>
    /// <param name="elementId">The Revit element id.</param>
    /// <param name="levelName">The resolved level name; empty when the level cannot be determined.</param>
    /// <param name="areaSquareMeters">The cladding area in square meters.</param>
    /// <param name="oldValueSquareMeters">The current parameter value in square meters, or <see langword="null" /> when the parameter is missing or empty.</param>
    /// <param name="parameterFound">Whether the write parameter already exists on the element.</param>
    /// <param name="status">The row status after the calculation.</param>
    public AreaRow(
        long elementId,
        string levelName,
        double areaSquareMeters,
        double? oldValueSquareMeters,
        bool parameterFound,
        AreaRowStatus status)
    {
        ElementId = elementId;
        LevelName = levelName ?? string.Empty;
        AreaSquareMeters = areaSquareMeters;
        OldValueSquareMeters = oldValueSquareMeters;
        ParameterFound = parameterFound;
        Status = status;
    }

    /// <summary>The Revit element id.</summary>
    public long ElementId { get; }

    /// <summary>The level the element belongs to; empty when it cannot be determined.</summary>
    public string LevelName { get; }

    /// <summary>The computed cladding area in square meters.</summary>
    public double AreaSquareMeters { get; }

    /// <summary>
    ///     The parameter value at the time of the calculation (or the last successful write), in square
    ///     meters; <see langword="null" /> when the parameter is missing, empty or not numeric.
    /// </summary>
    public double? OldValueSquareMeters { get; set; }

    /// <summary>Whether the write parameter already existed on the element when the run started.</summary>
    public bool ParameterFound { get; }

    /// <summary>The row status; the calculation sets the initial value and the write updates it.</summary>
    public AreaRowStatus Status { get; set; }

    /// <summary>Whether the row takes part in the write: only a calculated row still has to be written.</summary>
    public bool NeedsWrite => Status == AreaRowStatus.Calculated;
}
