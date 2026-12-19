using System.Linq;
using System.Windows.Controls;
using BimContour.Revit.FilterAssigner.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.FilterAssigner.Views;

/// <summary>
///     The «Результаты» tab: the per-value assignment outcome, filtered by the header filters of
///     the table.
/// </summary>
public sealed partial class ResultsTabView
{
    public ResultsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        // Column widths are keyed by column index: the «Пресет» column inserted before the category
        // column shifted the indexes, so the old key's widths must not apply to the new fixed columns
        // (a user-resized width would overflow the window and bring back the horizontal scrollbar).
        ColumnWidthsPersistence.Track(ResultsGrid, "FilterAssignerResultsV2", () => store.Load(), s => store.Save((AppSettings)s));

        // The view model arrives with the parent's DataContext binding, after the constructor.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ResultsTabViewModel viewModel)
                viewModel.AttachTableFilter(TableFiltering.EnsureController(ResultsGrid));
        };
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        => (DataContext as ResultsTabViewModel)?.SetSelectedRows(
            ResultsGrid.SelectedItems.Cast<AssignmentResultRowViewModel>().ToList());
}
