using System.Windows.Controls;
using BimContour.Revit.Tep.ViewModels;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.Tep.Views;

/// <summary>
///     The «Источники» tab: the documents the last calculation was made from and the snapshot
///     warnings.
/// </summary>
public sealed partial class TepSourcesView
{
    /// <summary>Creates the tab view.</summary>
    public TepSourcesView()
    {
        InitializeComponent();

        // The header-filter engine follows the table; the controller is attached to the view model
        // once the parent's DataContext binding has arrived.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is TepSourcesTabViewModel viewModel)
                viewModel.AttachTableFilter(TableFiltering.EnsureController(SourcesGrid));
        };
    }

    /// <summary>The documents table; the window restores and persists its column widths.</summary>
    public DataGrid SourcesTable => SourcesGrid;
}
