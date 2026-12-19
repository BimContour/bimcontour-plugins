using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using BimContour.Revit.ModelInitializator.ViewModels;

namespace BimContour.Revit.ModelInitializator.Views;

/// <summary>
///     The shared reference-library tab («Виды» / «Спецификации»): the folder tree, its drag-and-drop
///     and the row context menu. The data comes from a <see cref="LibraryViewModel" />.
/// </summary>
public sealed partial class LibraryTabView
{
    private System.Windows.Point _dragStart;
    private LibraryNodeViewModel? _dragSource;
    private TreeViewItem? _highlighted;
    private object? _highlightedBackground;

    /// <summary>
    ///     Initializes a new instance of the <see cref="LibraryTabView" /> class.
    /// </summary>
    public LibraryTabView()
    {
        InitializeComponent();
    }

    private void OnTreePreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Clicks inside the inline rename box belong to the text box, not to drag-and-drop.
        if (IsWithinTextBox(e.OriginalSource as DependencyObject))
        {
            _dragSource = null;
            return;
        }

        var node = FindNode(e.OriginalSource as DependencyObject);
        _dragSource = node is not null && (!node.IsFolder || !node.IsRoot) ? node : null;
        _dragStart = e.GetPosition(null);
    }

    private void OnFolderEditBoxIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not TextBox box || box.DataContext is not LibraryNodeViewModel { IsEditing: true }) return;
        if (e.NewValue is not true) return;

        // The box lives in the template permanently and only its visibility flips, so focus and
        // text selection are deferred until it actually shows up.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (box.DataContext is not LibraryNodeViewModel { IsEditing: true }) return;

            box.Focus();
            box.SelectAll();
        }));
    }

    private void OnFolderEditBoxPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || DataContext is not LibraryViewModel viewModel) return;
        if (box.DataContext is not LibraryNodeViewModel node) return;

        if (e.Key == Key.Enter)
        {
            viewModel.CommitFolderEditCommand.Execute(node);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            viewModel.CancelFolderEditCommand.Execute(node);
            e.Handled = true;
        }
    }

    private void OnFolderEditBoxLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not TextBox box || DataContext is not LibraryViewModel viewModel) return;
        if (box.DataContext is not LibraryNodeViewModel { IsEditing: true } node) return;

        viewModel.CommitFolderEditCommand.Execute(node);
    }

    private void OnTreeMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragSource is null || e.LeftButton != MouseButtonState.Pressed) return;

        var position = e.GetPosition(null);
        if (Math.Abs(position.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(position.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        var source = _dragSource;
        _dragSource = null;

        if (DataContext is LibraryViewModel viewModel && source.Item is { } item && !item.IsSelected)
            viewModel.SelectOnly(item);

        DragDrop.DoDragDrop(TreeGrid, new DataObject(typeof(LibraryNodeViewModel), source), DragDropEffects.Move);
    }

    private void OnTreeDragOver(object sender, DragEventArgs e)
    {
        var target = FindNode(e.OriginalSource as DependencyObject);
        var canDrop = DataContext is LibraryViewModel viewModel && viewModel.CanMoveNode(DragSource(e), target);

        e.Effects = canDrop ? DragDropEffects.Move : DragDropEffects.None;
        Highlight(canDrop ? FindContainer(e.OriginalSource as DependencyObject) : null);
        e.Handled = true;
    }

    private void OnTreeDragLeave(object sender, DragEventArgs e)
    {
        Highlight(null);
    }

    private void OnTreeDrop(object sender, DragEventArgs e)
    {
        Highlight(null);

        var target = FindNode(e.OriginalSource as DependencyObject);
        if (DataContext is LibraryViewModel viewModel)
            viewModel.MoveNodeToFolder(DragSource(e), target);
        e.Handled = true;
    }

    /// <summary>
    ///     Highlights the folder under the cursor while a valid drop is in progress, restoring the
    ///     item's previous background when the highlight moves or ends.
    /// </summary>
    private void Highlight(TreeViewItem? container)
    {
        if (ReferenceEquals(_highlighted, container)) return;

        if (_highlighted is not null)
        {
            _highlighted.SetValue(BackgroundProperty, _highlightedBackground ?? DependencyProperty.UnsetValue);
            _highlighted = null;
            _highlightedBackground = null;
        }

        if (container is null) return;

        _highlighted = container;
        _highlightedBackground = container.ReadLocalValue(BackgroundProperty);
        container.Background = TryFindResource("SubtleFillColorSecondaryBrush") as Brush;
    }

    private static LibraryNodeViewModel? DragSource(DragEventArgs e)
        => e.Data.GetDataPresent(typeof(LibraryNodeViewModel))
            ? e.Data.GetData(typeof(LibraryNodeViewModel)) as LibraryNodeViewModel
            : null;

    private static TreeViewItem? FindContainer(DependencyObject? source)
    {
        while (source is not null and not TreeViewItem)
            source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);

        return source as TreeViewItem;
    }

    private static bool IsWithinTextBox(DependencyObject? source)
    {
        while (source is not null and not TreeViewItem)
        {
            if (source is TextBox) return true;
            source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
        }

        return false;
    }

    private static LibraryNodeViewModel? FindNode(DependencyObject? source)
    {
        while (source is not null and not TreeViewItem)
            source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);

        return (source as TreeViewItem)?.DataContext as LibraryNodeViewModel;
    }
}
