using System.Linq;
using System.Windows.Controls;
using BimContour.Revit.SmartMarks.Core.Results;
using BimContour.Revit.SmartMarks.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.SmartMarks.Views;

/// <summary>The «Результаты» tab: the last run's placements, filtered by the header filters.</summary>
public sealed partial class ResultsTabView
{
    /// <summary>Creates the tab view.</summary>
    public ResultsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(
            ResultsGrid,
            SmartMarksConstants.ResultsColumnPrefix,
            () => store.Load(),
            settings => store.Save((AppSettings)settings));

        DataContextChanged += (_, _) =>
        {
            if (DataContext is ResultsTabViewModel viewModel)
                viewModel.AttachTableFilter(TableFiltering.EnsureController(ResultsGrid));
        };
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        => (DataContext as ResultsTabViewModel)?.SetSelectedRows(
            ResultsGrid.SelectedItems.Cast<TagPlacementRow>().ToList());
}
