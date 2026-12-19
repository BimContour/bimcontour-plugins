using System.Linq;
using System.Windows.Controls;
using BimContour.Revit.StubCode.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.StubCode.Views;

/// <summary>
///     The «Результаты» tab: the preview of a check run or the outcome of a write run, filtered by
///     the header filters of the table.
/// </summary>
public sealed partial class ResultsTabView
{
    public ResultsTabView()
    {
        InitializeComponent();

        // The header-filter engine and the empty-state message follow the table; the controller is
        // attached to the view model once the parent's DataContext binding has arrived.
        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(
            ResultsGrid,
            StubCodeConstants.ResultsColumnPrefix,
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
            ResultsGrid.SelectedItems.Cast<StubResultRowViewModel>().ToList());
}
