using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using BimContour.Revit.AssignerClass.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.AssignerClass.Views;

/// <summary>
///     The «Справочники» tab: the saved code sets of the library on the left, the editable rows of
///     the loaded set on the right. The code-behind wires the view conveniences — double-click
///     loads a library set, a row added by the button is focused for immediate typing, and the
///     column widths persist.
/// </summary>
public sealed partial class LibrariesTabView
{
    public LibrariesTabView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(
            RowsGrid,
            "AssignerClassCodesEditor",
            () => store.Load(),
            settings => store.Save((AppSettings)settings));
    }

    private void OnDataContextChanged(object? sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is CodesLibraryTabViewModel oldViewModel)
            oldViewModel.RowAddedForEdit -= OnRowAddedForEdit;
        if (e.NewValue is CodesLibraryTabViewModel newViewModel)
            newViewModel.RowAddedForEdit += OnRowAddedForEdit;
    }

    /// <summary>Double-click on a library name loads the set.</summary>
    private void OnLibraryDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is CodesLibraryTabViewModel viewModel)
            viewModel.LoadCommand.Execute(null);
    }

    /// <summary>
    ///     Syncs the multi-row selection into the view model, so «Удалить» removes every
    ///     highlighted заготовка, not just the last clicked one.
    /// </summary>
    private void OnLibrarySelectionChanged(object sender, SelectionChangedEventArgs e)
        => (DataContext as CodesLibraryTabViewModel)?.SetSelectedLibraryRows(
            LibraryList.SelectedItems.Cast<string>().ToList());

    /// <summary>
    ///     The row created by «Добавить строку» gets scrolled into view and its code cell starts
    ///     editing immediately. Best-effort: when the grid is not ready for the edit, the row stays
    ///     selected and the user clicks it.
    /// </summary>
    private void OnRowAddedForEdit(CodeEntryRowViewModel row)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            try
            {
                RowsGrid.ScrollIntoView(row);
                RowsGrid.CurrentCell = new DataGridCellInfo(row, RowsGrid.Columns[0]);
                RowsGrid.BeginEdit();
            }
            catch (InvalidOperationException)
            {
                // The row is not realized yet; the user edits it with a click.
            }
        }));
    }
}
