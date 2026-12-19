namespace BimContour.Revit.ElementVolume.Core.Volume;

/// <summary>
///     The calculation result of one element: the identity the table shows, the computed volume, the
///     current parameter value and the row status. The Revit service fills the row during the
///     calculation and updates the status and the current value during the write; the table wraps it
///     into a view model and never changes it otherwise.
/// </summary>
public sealed class VolumeRow
{
    /// <summary>
    ///     Creates the row of one element.
    /// </summary>
    /// <param name="elementId">The Revit element id.</param>
    /// <param name="categoryName">The localized category name, as Revit reports it.</param>
    /// <param name="typeName">The element type name; empty when the element has no type.</param>
    /// <param name="volumeCubicMeters">The computed volume in cubic meters, without finishing materials.</param>
    /// <param name="oldValueCubicMeters">The current parameter value in cubic meters, or <see langword="null" /> when the parameter is missing or empty.</param>
    /// <param name="parameterFound">Whether the parameter already exists on the element.</param>
    /// <param name="status">The row status after the calculation.</param>
    public VolumeRow(
        long elementId,
        string categoryName,
        string typeName,
        double volumeCubicMeters,
        double? oldValueCubicMeters,
        bool parameterFound,
        VolumeStatus status)
    {
        ElementId = elementId;
        CategoryName = categoryName ?? string.Empty;
        TypeName = typeName ?? string.Empty;
        VolumeCubicMeters = volumeCubicMeters;
        OldValueCubicMeters = oldValueCubicMeters;
        ParameterFound = parameterFound;
        Status = status;
    }

    /// <summary>The Revit element id.</summary>
    public long ElementId { get; }

    /// <summary>The localized category name, as Revit reports it.</summary>
    public string CategoryName { get; }

    /// <summary>The element type name; empty when the element has no type.</summary>
    public string TypeName { get; }

    /// <summary>The computed volume in cubic meters — the sum of the counted material volumes.</summary>
    public double VolumeCubicMeters { get; }

    /// <summary>
    ///     The parameter value at the time of the calculation (or the last successful write), in
    ///     cubic meters; <see langword="null" /> when the parameter is missing, empty or not numeric.
    /// </summary>
    public double? OldValueCubicMeters { get; set; }

    /// <summary>Whether the parameter already existed on the element when the run started.</summary>
    public bool ParameterFound { get; }

    /// <summary>The row status; the calculation sets the initial value and the write updates it.</summary>
    public VolumeStatus Status { get; set; }

    /// <summary>Whether the row takes part in the write: only a calculated row still has to be written.</summary>
    public bool NeedsWrite => Status == VolumeStatus.Calculated;
}
