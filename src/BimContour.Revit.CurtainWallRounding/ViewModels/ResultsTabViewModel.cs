using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.CurtainWallRounding.Models;
using BimContour.Revit.Ui.Collections;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.CurtainWallRounding.ViewModels;

/// <summary>
///     The «Результаты» tab: the preview of a calculation or the outcome of a rounding run, one row
///     per curtain wall in scope, filtered by the header filters of the table.
/// </summary>
public sealed partial class ResultsTabViewModel : ObservableObject
{
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial string SummaryText { get; set; }

    public ResultsTabViewModel()
    {
        IsEmpty = true;
        SummaryText = string.Empty;
    }

    /// <summary>The displayed rows after the table filters.</summary>
    public BulkObservableCollection<RoundingRowViewModel> Rows { get; } = new();

    /// <summary>Replaces the table with a new plan or run projection.</summary>
    /// <param name="rows">The plan rows, ordered by element id.</param>
    /// <param name="summary">The one-line summary shown above the table.</param>
    public void Show(IReadOnlyList<RoundingRow> rows, string summary)
    {
        Rows.ReplaceAll(rows.Select(row => new RoundingRowViewModel(row)));
        IsEmpty = Rows.Count == 0;
        SummaryText = summary;
    }

    /// <summary>Clears the table and the summary line when the plan is invalidated.</summary>
    public void Reset()
    {
        Rows.ReplaceAll(Array.Empty<RoundingRowViewModel>());
        IsEmpty = true;
        SummaryText = string.Empty;
    }
}
