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
///     The «Предпросмотр» tab: the «Было/Стало» table with the master/group checkboxes, the header
///     filters, the column grouping and the right-click selection of rows in Revit.
/// </summary>
public sealed partial class PreviewTabView
{
    private bool _resettingGroupCheckBoxes;

    public PreviewTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        // The old "AssignerPreview" key holds 20-px widths for the table's columns — narrower than
        // any header — so the fixed columns (the checkbox, «Было»/«Стало», «Статус», «Число») were
        // restored squeezed and the user had to drag each header on every open. The versioned key
        // starts from the XAML widths; the widths the user drags are restored from it from then on.
        ColumnWidthsPersistence.Track(
            PreviewGrid,
            "AssignerPreviewV2",
            () => store.Load(),
            settings => store.Save((AppSettings)settings));

        // The view model arrives with the parent's DataContext binding, after the constructor.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is PreviewTabViewModel viewModel)
            {
                viewModel.AttachTableFilter(TableFiltering.EnsureController(PreviewGrid));
                viewModel.RowsRebuilt += ResetGroupCheckBoxes;
            }
        };
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        => (DataContext as PreviewTabViewModel)?.SetSelectedRows(
            PreviewGrid.SelectedItems.Cast<PreviewRowViewModel>().ToList());

    // The rebuild reset sets IsChecked in code, which raises the routed events; they must not
    // uncheck the rows the rebuild has just built.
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
        if (DataContext is not PreviewTabViewModel viewModel) return;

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
        if (DataContext is not PreviewTabViewModel viewModel) return;

        var source = e.OriginalSource as DependencyObject;
        if (FindAncestor<DataGridRow>(source) is { Item: PreviewRowViewModel row })
        {
            // Keep a multi-row selection when the clicked row is already part of it; otherwise the
            // grid highlight moves to the clicked row, so it matches what «Выделить в модели» targets.
            if (!PreviewGrid.SelectedItems.Contains(row))
            {
                PreviewGrid.SelectedItems.Clear();
                PreviewGrid.SelectedItems.Add(row);
            }

            viewModel.SetSelectedRows(PreviewGrid.SelectedItems.Cast<PreviewRowViewModel>().ToList());
            return;
        }

        // A header right-click opens its own grouping menu; it must not touch the row selection.
        if (FindAncestor<DataGridColumnHeader>(source) is not null) return;

        // The group target covers the whole group, which a single-row highlight cannot express, so
        // the grid highlight is cleared; the action bar still shows the group's row count.
        PreviewGrid.SelectedItems.Clear();

        if (FindGroup(source) is { } group)
            viewModel.SetSelectedRows(CollectRows(group));
        else
            viewModel.SetSelectedRows(Array.Empty<PreviewRowViewModel>());
    }

    /// <summary>
    ///     Unchecks every group header checkbox after a table rebuild. The group checkboxes have no
    ///     binding, so a stale check would claim the freshly built rows are already covered.
    /// </summary>
    private void ResetGroupCheckBoxes() => Dispatcher.BeginInvoke(
        new Action(() =>
        {
            _resettingGroupCheckBoxes = true;
            try
            {
                UncheckGroupHeaders(PreviewGrid);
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

    private static List<PreviewRowViewModel> CollectRows(CollectionViewGroup group)
    {
        var rows = new List<PreviewRowViewModel>();
        AddRows(group, rows);
        return rows;
    }

    private static void AddRows(CollectionViewGroup group, List<PreviewRowViewModel> rows)
    {
        foreach (var item in group.Items)
        {
            switch (item)
            {
                case PreviewRowViewModel row:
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
