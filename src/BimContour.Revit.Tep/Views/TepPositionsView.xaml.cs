using System.Windows.Controls;
using BimContour.Revit.Tep.ViewModels;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.Tep.Views;

/// <summary>
///     The «Расчёт» tab: the calculate and copy actions, the positions table with its header filters,
///     the calculation trace of the selected position and the contour check actions.
/// </summary>
public sealed partial class TepPositionsView
{
    /// <summary>Creates the tab view.</summary>
    public TepPositionsView()
    {
        InitializeComponent();

        // The header-filter engine and the empty-state message follow the table; the controller is
        // attached to the view model once the parent's DataContext binding has arrived.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is TepPositionsTabViewModel viewModel)
                viewModel.AttachTableFilter(TableFiltering.EnsureController(PositionsGrid));
        };
    }

    /// <summary>The positions table; the window restores and persists its column widths.</summary>
    public DataGrid PositionsTable => PositionsGrid;
}
