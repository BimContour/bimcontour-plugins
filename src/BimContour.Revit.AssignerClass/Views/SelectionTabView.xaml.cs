using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BimContour.Revit.AssignerClass.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.AssignerClass.Views;

// Дубль PreviewTabView.xaml.cs — кандидат на вынос в BimContour.Revit.Ui
/// <summary>
///     The «Выбор» tab: the snapshot table with the master/group checkboxes, the header filters,
///     the column grouping and the right-click selection of rows in Revit.
/// </summary>
public sealed partial class SelectionTabView
{
    private bool _resettingGroupCheckBoxes;

    public SelectionTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        // The old "AssignerSelection" key holds 20-px widths for the table's columns — narrower
        // than any header — so the fixed columns (the checkbox, «Код», «Число») were restored
        // squeezed and the user had to drag each header on every open. The versioned key starts
        // from the XAML widths; the widths the user drags are restored from it from then on.
        ColumnWidthsPersistence.Track(
            SelectionGrid,
            "AssignerSelectionV2",
            () => store.Load(),
            settings => store.Save((AppSettings)settings));

        // The view model arrives with the parent's DataContext binding, after the constructor.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is SelectionTabViewModel viewModel)
            {
                viewModel.AttachTableFilter(TableFiltering.EnsureController(SelectionGrid));
                viewModel.RowsRebuilt += ResetGroupCheckBoxes;
            }
        };
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        => (DataContext as SelectionTabViewModel)?.SetSelectedRows(
            SelectionGrid.SelectedItems.Cast<SelectionRowViewModel>().ToList());

    // The rebuild reset sets IsChecked in code, which raises the routed events; they must not
    // uncheck the rows the rebuild has just restored.
    private void OnGroupChecked(object sender, RoutedEventArgs e)
    {
        if (!_resettingGroupCheckBoxes) SetGroupSelection(sender, true);
    }

    private void OnGroupUnchecked(object sender, RoutedEventArgs e)
    {
        if (!_resettingGroupCheckBoxes) SetGroupSelection(sender, false);
    }

    private void SetGroupSelection(object sender, bool isSelected)
    {
        if (DataContext is not SelectionTabViewModel viewModel) return;

        // The group header template's DataContext is the CollectionViewGroup it renders.
        if (sender is FrameworkElement { DataContext: CollectionViewGroup group })
            viewModel.SetGroupSelection(group, isSelected);
    }

    /// <summary>
    ///     Remembers what the right-click landed on before the context menu opens: a row, the
    ///     current multi-row selection, or a whole group. The menu item then runs the inherited
    ///     <c>SelectInRevitCommand</c> against that set.
    /// </summary>
    private void OnGridPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not SelectionTabViewModel viewModel) return;

        var source = e.OriginalSource as DependencyObject;
        if (FindAncestor<DataGridRow>(source) is { Item: SelectionRowViewModel row })
        {
            // Keep a multi-row selection when the clicked row is already part of it; otherwise the
            // grid highlight moves to the clicked row, so it matches what «Выделить в модели» targets.
            if (!SelectionGrid.SelectedItems.Contains(row))
            {
                SelectionGrid.SelectedItems.Clear();
                SelectionGrid.SelectedItems.Add(row);
            }

            viewModel.SetSelectedRows(SelectionGrid.SelectedItems.Cast<SelectionRowViewModel>().ToList());
            return;
        }

        // A header right-click opens its own grouping menu; it must not touch the row selection.
        if (FindAncestor<DataGridColumnHeader>(source) is not null) return;

        // The group target covers the whole group, which a single-row highlight cannot express, so
        // the grid highlight is cleared; the action bar still shows the group's row count.
        SelectionGrid.SelectedItems.Clear();

        if (FindGroup(source) is { } group)
            viewModel.SetSelectedRows(CollectRows(group));
        else
            viewModel.SetSelectedRows(Array.Empty<SelectionRowViewModel>());
    }

    /// <summary>
    ///     Unchecks every group header checkbox after a table rebuild. The group checkboxes have no
    ///     binding, so a stale check would claim the freshly collected rows are already covered.
    /// </summary>
    private void ResetGroupCheckBoxes() => Dispatcher.BeginInvoke(
        new Action(() =>
        {
            _resettingGroupCheckBoxes = true;
            try
            {
                UncheckGroupHeaders(SelectionGrid);
            }
            finally
            {
                _resettingGroupCheckBoxes = false;
            }
        }),
        DispatcherPriority.Loaded);

    /// <summary>Walks the visual tree and unchecks the boxes rendered inside group headers.</summary>
    private static void UncheckGroupHeaders(DependencyObject root)
    {
        var children = VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < children; index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is GroupItem group)
                UncheckCheckBoxes(group);
            else
                UncheckGroupHeaders(child);
        }
    }

    private static void UncheckCheckBoxes(DependencyObject root)
    {
        if (root is CheckBox checkBox) checkBox.IsChecked = false;

        var children = VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < children; index++)
            UncheckCheckBoxes(VisualTreeHelper.GetChild(root, index));
    }

    private static List<SelectionRowViewModel> CollectRows(CollectionViewGroup group)
    {
        var rows = new List<SelectionRowViewModel>();
        AddRows(group, rows);
        return rows;
    }

    private static void AddRows(CollectionViewGroup group, List<SelectionRowViewModel> rows)
    {
        foreach (var item in group.Items)
        {
            switch (item)
            {
                case SelectionRowViewModel row:
                    rows.Add(row);
                    break;
                case CollectionViewGroup nested:
                    AddRows(nested, rows);
                    break;
            }
        }
    }

    /// <summary>
    ///     The group whose header hosts <paramref name="source" />. WPF's row group header control
    ///     is internal, so the group is found by the DataContext the header template renders;
    ///     rows are handled before this lookup.
    /// </summary>
    private static CollectionViewGroup? FindGroup(DependencyObject? source)
    {
        var current = source;
        while (current is not null)
        {
            if (current is FrameworkElement { DataContext: CollectionViewGroup group }) return group;
            current = GetParent(current);
        }

        return null;
    }

    private static T? FindAncestor<T>(DependencyObject? child) where T : DependencyObject
    {
        var current = child;
        while (current is not null)
        {
            if (current is T match) return match;
            current = GetParent(current);
        }

        return null;
    }

    private static DependencyObject? GetParent(DependencyObject current) =>
        current is Visual or System.Windows.Media.Media3D.Visual3D
            ? VisualTreeHelper.GetParent(current)
            : LogicalTreeHelper.GetParent(current);
}
