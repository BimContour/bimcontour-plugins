using System.Linq;
using System.Windows.Controls;
using BimContour.Revit.ParameterManager.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.ParameterManager.Views;

/// <summary>
///     The «Результаты» tab: the per-value transfer outcome, filtered by the header filters of the
///     table.
/// </summary>
public sealed partial class ResultsTabView
{
    public ResultsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(ResultsGrid, "ParameterManagerResults", () => store.Load(), s => store.Save((AppSettings)s));

        // The view model arrives with the parent's DataContext binding, after the constructor.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ResultsViewModel viewModel)
                viewModel.AttachTableFilter(TableFiltering.EnsureController(ResultsGrid));
        };
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        => (DataContext as ResultsViewModel)?.SetSelectedRows(
            ResultsGrid.SelectedItems.Cast<ResultRowItem>().ToList());
}
