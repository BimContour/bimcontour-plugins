using System.Windows.Controls;
using BimContour.Revit.Tep.ViewModels;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.Tep.Views;

/// <summary>
///     The «Результаты» tab: what the plugin built in the active document — check elements by position
///     code and the messages of the last build/remove/show operation.
/// </summary>
public sealed partial class TepResultsView
{
    /// <summary>Creates the tab view.</summary>
    public TepResultsView()
    {
        InitializeComponent();

        // The header-filter engines follow the tables; the controllers are attached to the view model
        // once the parent's DataContext binding has arrived.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not TepResultsTabViewModel viewModel) return;

            viewModel.AttachCountsFilter(TableFiltering.EnsureController(CountsGrid));
            viewModel.AttachMessagesFilter(TableFiltering.EnsureController(MessagesGrid));
        };
    }

    /// <summary>The check elements table; the window restores and persists its column widths.</summary>
    public DataGrid CountsTable => CountsGrid;

    /// <summary>The operation messages table; the window restores and persists its column widths.</summary>
    public DataGrid MessagesTable => MessagesGrid;
}
