using System.Linq;
using System.Windows.Controls;
using BimContour.Revit.RoomPurpose.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.RoomPurpose.Views;

/// <summary>
///     The «Результаты» tab: the per-door fill outcome, filtered by the header filters of the
///     table.
/// </summary>
public sealed partial class ResultsTabView
{
    public ResultsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        // Column widths are keyed by column index: the old key holds the squeezed widths the
        // star-sized columns were frozen at, so the new key starts from the defaults below.
        ColumnWidthsPersistence.Track(ResultsGrid, "RoomPurposeResultsV2", () => store.Load(), s => store.Save((AppSettings)s));

        // The view model arrives with the parent's DataContext binding, after the constructor.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ResultsTabViewModel viewModel)
                viewModel.AttachTableFilter(TableFiltering.EnsureController(ResultsGrid));
        };
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        => (DataContext as ResultsTabViewModel)?.SetSelectedRows(
            ResultsGrid.SelectedItems.Cast<RoomResultRowViewModel>().ToList());
}
