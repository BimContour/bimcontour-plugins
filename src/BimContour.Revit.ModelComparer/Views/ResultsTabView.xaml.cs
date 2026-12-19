using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BimContour.Revit.ModelComparer.ViewModels;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.ModelComparer.Views;

/// <summary>
///     The «Результаты» tab: the reported differences (code and geometry) with the header filters and
///     the commands that select them in the old or the new model.
/// </summary>
public sealed partial class ResultsTabView
{
    /// <summary>Initializes the tab.</summary>
    public ResultsTabView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    internal DataGrid ResultsGrid => ResultsTable;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (args.NewValue is ResultsTabViewModel viewModel)
            viewModel.AttachTableFilter(TableFiltering.EnsureController(ResultsTable));
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs args)
        => (DataContext as ResultsTabViewModel)?.SetSelectedRows(
            ResultsTable.SelectedItems.Cast<ResultRowViewModel>().ToList());

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs args)
    {
        if (ItemsControl.ContainerFromElement(ResultsTable, args.OriginalSource as DependencyObject) is not DataGridRow row) return;
        if (row.Item is not ResultRowViewModel result) return;
        if (DataContext is not ResultsTabViewModel viewModel) return;

        viewModel.SelectRowCommand.Execute(result);
    }
}
