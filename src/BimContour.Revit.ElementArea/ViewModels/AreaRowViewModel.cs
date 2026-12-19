using System.Globalization;
using BimContour.Revit.ElementArea.Localization;
using BimContour.Revit.ElementArea.Models;

namespace BimContour.Revit.ElementArea.ViewModels;

/// <summary>
///     One row of the «Площадь» table. The view model is a read-only projection of an
///     <see cref="AreaRow" />: the service owns the row, and after a write the view model is recreated
///     from the updated row, so the display never goes out of sync with the model.
/// </summary>
public sealed class AreaRowViewModel
{
    /// <summary>Creates the row view model.</summary>
    /// <param name="row">The calculation row to display.</param>
    public AreaRowViewModel(AreaRow row) => Row = row ?? throw new ArgumentNullException(nameof(row));

    /// <summary>The underlying calculation row.</summary>
    public AreaRow Row { get; }

    /// <summary>The element id — the sort value of the id column.</summary>
    public long ElementId => Row.ElementId;

    /// <summary>The element id as text (the table filters by the displayed text).</summary>
    public string ElementIdText => Row.ElementId.ToString(CultureInfo.InvariantCulture);

    /// <summary>The level name; a dash when the level cannot be determined.</summary>
    public string LevelName => string.IsNullOrWhiteSpace(Row.LevelName)
        ? ElementAreaText.NoValueText
        : Row.LevelName;

    /// <summary>The computed area — the sort value of the area column.</summary>
    public double AreaSquareMeters => Row.AreaSquareMeters;

    /// <summary>The computed area as text with three decimals.</summary>
    public string AreaText => AreaFormat.Value(Row.AreaSquareMeters);

    /// <summary>The localized row status.</summary>
    public string StatusText => ElementAreaText.RowStatus(Row.Status);

    /// <summary>Whether the row is a problem the user has to look at (drives the warning color).</summary>
    public bool HasProblem => Row.Status is AreaRowStatus.WriteError
        or AreaRowStatus.WorksetNotEditable
        or AreaRowStatus.WrongParameterType
        or AreaRowStatus.ReadOnly
        or AreaRowStatus.NoParameter;
}
