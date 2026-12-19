using System.Globalization;
using BimContour.Revit.RailingFlip.Localization;
using BimContour.Revit.RailingFlip.Models;

namespace BimContour.Revit.RailingFlip.ViewModels;

/// <summary>
///     One row of the railing table. The view model is a read-only projection of a
///     <see cref="RailingRow" />: the service owns the row, and after a turn the view model is
///     recreated from the updated row, so the display never goes out of sync with the model.
/// </summary>
public sealed class RailingRowViewModel
{
    /// <summary>Creates the row view model.</summary>
    /// <param name="row">The captured railing row to display.</param>
    public RailingRowViewModel(RailingRow row) => Row = row ?? throw new ArgumentNullException(nameof(row));

    /// <summary>The underlying railing row.</summary>
    public RailingRow Row { get; }

    /// <summary>The element id — the sort value of the id column.</summary>
    public long ElementId => Row.ElementId;

    /// <summary>The element id as text (the table filters by the displayed text).</summary>
    public string ElementIdText => Row.ElementId.ToString(CultureInfo.InvariantCulture);

    /// <summary>The railing type name; a dash when it cannot be read.</summary>
    public string TypeName => string.IsNullOrWhiteSpace(Row.TypeName) ? RailingFlipText.NoValueText : Row.TypeName;

    /// <summary>The base level name; a dash when it cannot be read.</summary>
    public string LevelName => string.IsNullOrWhiteSpace(Row.LevelName) ? RailingFlipText.NoValueText : Row.LevelName;

    /// <summary>The workset name; a dash when it cannot be read or the document is not workshared.</summary>
    public string WorksetName => string.IsNullOrWhiteSpace(Row.WorksetName) ? RailingFlipText.NoValueText : Row.WorksetName;

    /// <summary>The localized row status.</summary>
    public string StatusText => RailingFlipText.RowStatus(Row.Status);

    /// <summary>The API detail of the failure, or an empty string.</summary>
    public string Detail => Row.Detail;

    /// <summary>Whether the row is a problem the user has to look at (drives the warning color).</summary>
    public bool HasProblem => Row.Status is RailingRowStatus.Error
        or RailingRowStatus.WorksetNotEditable
        or RailingRowStatus.NotFound;
}
