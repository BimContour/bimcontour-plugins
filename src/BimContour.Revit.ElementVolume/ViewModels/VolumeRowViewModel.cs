using System.Globalization;
using BimContour.Revit.ElementVolume.Core.Volume;
using BimContour.Revit.ElementVolume.Localization;

namespace BimContour.Revit.ElementVolume.ViewModels;

/// <summary>
///     One row of the «Расчёт» table. The view model is a read-only projection of a
///     <see cref="VolumeRow" />: the service owns the row, and after a write the view model is
///     recreated from the updated row, so the display never goes out of sync with the model.
/// </summary>
public sealed class VolumeRowViewModel
{
    private const string EmptyValue = "—";

    /// <summary>Creates the row view model.</summary>
    /// <param name="row">The calculation row to display.</param>
    public VolumeRowViewModel(VolumeRow row) => Row = row ?? throw new ArgumentNullException(nameof(row));

    /// <summary>The underlying calculation row.</summary>
    public VolumeRow Row { get; }

    /// <summary>The element id as text (the table filters and sorts by the displayed text).</summary>
    public string ElementIdText => Row.ElementId.ToString(CultureInfo.InvariantCulture);

    /// <summary>The localized category name.</summary>
    public string CategoryName => Row.CategoryName;

    /// <summary>The element type name.</summary>
    public string TypeName => Row.TypeName;

    /// <summary>The computed volume as text with three decimals.</summary>
    public string VolumeText => VolumeRules.Format(Row.VolumeCubicMeters);

    /// <summary>The current parameter value as text; a dash when the parameter is missing or empty.</summary>
    public string CurrentValueText => Row.OldValueCubicMeters is { } value
        ? VolumeRules.Format(value)
        : EmptyValue;

    /// <summary>The localized row status.</summary>
    public string StatusText => ElementVolumeText.RowStatus(Row.Status);

    /// <summary>The computed volume — the sort value of the volume column.</summary>
    public double VolumeCubicMeters => Row.VolumeCubicMeters;

    /// <summary>The current parameter value — the sort value of the current-value column.</summary>
    public double? OldValueCubicMeters => Row.OldValueCubicMeters;

    /// <summary>Whether the row is a problem the user has to look at (drives the warning color).</summary>
    public bool HasProblem => Row.Status is VolumeStatus.WriteError
        or VolumeStatus.WorksetNotEditable
        or VolumeStatus.WrongParameterType
        or VolumeStatus.ReadOnly
        or VolumeStatus.NoParameter;
}
