using System.Globalization;
using BimContour.Revit.PanelToWall.Localization;
using BimContour.Revit.PanelToWall.Models;

namespace BimContour.Revit.PanelToWall.ViewModels;

/// <summary>
///     One row of the curtain wall table. The view model is a read-only projection of a
///     <see cref="PanelToWallRow" />: the service owns the row, and after a run the view model is
///     recreated from the updated row, so the display never goes out of sync with the model.
/// </summary>
public sealed class PanelToWallRowViewModel
{
    /// <summary>Creates the row view model.</summary>
    /// <param name="row">The captured curtain wall row to display.</param>
    public PanelToWallRowViewModel(PanelToWallRow row) => Row = row ?? throw new ArgumentNullException(nameof(row));

    /// <summary>The underlying curtain wall row.</summary>
    public PanelToWallRow Row { get; }

    /// <summary>The curtain wall id — the sort value of the first column.</summary>
    public long HostId => Row.HostId;

    /// <summary>The curtain wall id as text (the table filters by the displayed text).</summary>
    public string HostIdText => Row.HostId.ToString(CultureInfo.InvariantCulture);

    /// <summary>The bottom-row panel ids as text; a dash when they cannot be read.</summary>
    public string PanelIdsText => Row.PanelIds.Count == 0
        ? PanelToWallText.NoValueText
        : string.Join(", ", Row.PanelIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));

    /// <summary>The bottom-row panel type name(s); a dash when they cannot be read.</summary>
    public string PanelTypeName => string.IsNullOrWhiteSpace(Row.PanelTypeName) ? PanelToWallText.NoValueText : Row.PanelTypeName;

    /// <summary>The curtain wall level name; a dash when it cannot be read.</summary>
    public string LevelName => string.IsNullOrWhiteSpace(Row.LevelName) ? PanelToWallText.NoValueText : Row.LevelName;

    /// <summary>The workset name; a dash when it cannot be read or the document is not workshared.</summary>
    public string WorksetName => string.IsNullOrWhiteSpace(Row.WorksetName) ? PanelToWallText.NoValueText : Row.WorksetName;

    /// <summary>
    ///     The localized row status; a skipped row shows its reason right in the status column
    ///     («Пропуск: (причина)») instead of hiding it in a tooltip.
    /// </summary>
    public string StatusText => Row.Status == PanelToWallRowStatus.Skipped && !string.IsNullOrWhiteSpace(Row.Detail)
        ? PanelToWallText.SkippedWithReasonText(Row.Detail.Trim())
        : PanelToWallText.RowStatus(Row.Status);

    /// <summary>The reason of a skip/error, or the success note.</summary>
    public string Detail => Row.Detail;

    /// <summary>The result/error text for the «Результаты» table; a dash when empty.</summary>
    public string ResultText => string.IsNullOrWhiteSpace(Row.Detail) ? PanelToWallText.NoValueText : Row.Detail;

    /// <summary>Whether the row is a problem the user has to look at (drives the warning color).</summary>
    public bool HasProblem => Row.Status is PanelToWallRowStatus.Skipped
        or PanelToWallRowStatus.Error
        or PanelToWallRowStatus.WorksetNotEditable
        or PanelToWallRowStatus.NotFound;
}
