using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using BimContour.Revit.ParameterValidator.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.ParameterValidator.Views;

/// <summary>
///     The «Отчёт» tab: the two diagrams, the element table filtered by the header filters and the
///     chart filter, and the selection of the table rows in Revit.
/// </summary>
public sealed partial class ReportTabView
{
    public ReportTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        // The old key holds the widths of the narrow default columns (keyed by column index), so
        // the table opened with every column cut until the user dragged each header. The new key
        // starts from the content-sized defaults of the report view, and the user's own widths are
        // restored from then on.
        ColumnWidthsPersistence.Track(
            ReportGrid,
            "ParameterValidatorReportV2",
            () => store.Load(),
            settings => store.Save((AppSettings)settings));

        // The view model arrives with the parent's DataContext binding, after the constructor.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not ReportTabViewModel viewModel) return;

            var controller = TableFiltering.EnsureController(ReportGrid);
            // The base handler first, so this tab's empty state sees the applied column filter.
            viewModel.AttachTableFilter(controller);
            viewModel.AttachChartFilter(controller);
        };
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        => (DataContext as ReportTabViewModel)?.SetSelectedRows(
            ReportGrid.SelectedItems.Cast<ResultRowViewModel>().ToList());

    /// <summary>
    ///     Remembers what the right-click landed on: the row under the mouse joins the current
    ///     multi-row selection (or replaces it), so the action bar targets exactly what is
    ///     highlighted. A column header right-click opens its filter popup and must not touch the
    ///     row selection.
    /// </summary>
    private void OnGridPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not ReportTabViewModel viewModel) return;

        var source = e.OriginalSource as DependencyObject;
        if (FindAncestor<DataGridRow>(source) is { Item: ResultRowViewModel row })
        {
            if (!ReportGrid.SelectedItems.Contains(row))
            {
                ReportGrid.SelectedItems.Clear();
                ReportGrid.SelectedItems.Add(row);
            }

            viewModel.SetSelectedRows(ReportGrid.SelectedItems.Cast<ResultRowViewModel>().ToList());
            return;
        }

        if (FindAncestor<DataGridColumnHeader>(source) is not null) return;

        ReportGrid.SelectedItems.Clear();
        viewModel.SetSelectedRows(Array.Empty<ResultRowViewModel>());
    }

    private static T? FindAncestor<T>(DependencyObject? source) where T : DependencyObject
    {
        while (source is not null)
        {
            if (source is T target) return target;
            source = VisualTreeHelper.GetParent(source);
        }

        return null;
    }

    private void OnStatusChartMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not ReportTabViewModel viewModel) return;

        var index = PieSliceHitTester.FindSlice(StatusChartView, e);
        // A click on the empty part of the plot clears the filter, like the window background.
        if (index < 0) viewModel.ClearChartFilters();
        else viewModel.ToggleStatusSlice(index);
    }

    private void OnCategoryChartMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not ReportTabViewModel viewModel) return;

        var index = PieSliceHitTester.FindSlice(CategoryChartView, e);
        if (index < 0) viewModel.ClearChartFilters();
        else viewModel.ToggleCategorySlice(index);
    }

    /// <summary>A click that landed on the tab background itself (not on a control) clears the filter.</summary>
    private void OnRootGridMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, RootGrid)) return;

        (DataContext as ReportTabViewModel)?.ClearChartFilters();
    }
}
