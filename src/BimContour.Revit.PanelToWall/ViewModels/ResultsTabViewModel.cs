using System.Globalization;
using BimContour.Revit.PanelToWall.Localization;
using BimContour.Revit.PanelToWall.Models;
using BimContour.Revit.Ui.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using Visibility = System.Windows.Visibility;

namespace BimContour.Revit.PanelToWall.ViewModels;

/// <summary>
///     The «Результаты» tab, which appears after a replacement run. It keeps the rows the run actually
///     attempted (done, error, workset not checked out, not found), so the outcome stays available
///     after the «Витражи» table is re-read for another selection. Skipped rows are not results and
///     stay in the main table only. The tab is hidden until the first non-empty result.
/// </summary>
public sealed partial class ResultsTabViewModel : ObservableObject
{
    [ObservableProperty] private bool _isVisible;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _summary = string.Empty;

    /// <summary>Rows of the last replacement run that were attempted.</summary>
    public BulkObservableCollection<PanelToWallRowViewModel> Rows { get; } = new();

    /// <summary>Visibility of the «Результаты» tab; collapsed until results exist.</summary>
    public Visibility Visibility => IsVisible ? Visibility.Visible : Visibility.Collapsed;

    partial void OnIsVisibleChanged(bool value) => OnPropertyChanged(nameof(Visibility));

    /// <summary>
    ///     Replaces the results with the attempted rows of a finished run. A run in which nothing was
    ///     attempted leaves the tab hidden.
    /// </summary>
    /// <param name="rows">All rows of the run, with their final statuses.</param>
    public void Show(IReadOnlyList<PanelToWallRow> rows)
    {
        var attempted = rows
            .Where(row => row.Status is PanelToWallRowStatus.Done
                or PanelToWallRowStatus.Error
                or PanelToWallRowStatus.WorksetNotEditable
                or PanelToWallRowStatus.NotFound)
            .ToList();

        Rows.ReplaceAll(attempted.Select(row => new PanelToWallRowViewModel(row)));
        IsEmpty = Rows.Count == 0;
        IsVisible = Rows.Count > 0;

        if (attempted.Count == 0)
        {
            Summary = string.Empty;
            return;
        }

        var done = attempted.Count(row => row.Status == PanelToWallRowStatus.Done);
        Summary = string.Format(
            CultureInfo.CurrentCulture,
            PanelToWallText.ResultsSummaryFormatText,
            attempted.Count,
            done,
            attempted.Count - done);
    }

    /// <summary>Hides the tab and drops its rows, e.g. when the active document changes.</summary>
    public void Clear()
    {
        Rows.ReplaceAll(Array.Empty<PanelToWallRowViewModel>());
        IsEmpty = true;
        IsVisible = false;
        Summary = string.Empty;
    }
}
