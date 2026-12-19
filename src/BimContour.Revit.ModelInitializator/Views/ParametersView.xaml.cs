using System.Windows;
using BimContour.Revit.ModelInitializator.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.ModelInitializator.Views;

/// <summary>
///     Represents the parameters tab.
/// </summary>
public sealed partial class ParametersView
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="ParametersView" /> class.
    /// </summary>
    public ParametersView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(TableGrid, "Parameters", () => store.Load(), s => store.Save((AppSettings)s));

        // The view model arrives with the parent's DataContext binding, after the constructor.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ParametersViewModel viewModel)
                viewModel.AttachTableFilter(TableFiltering.EnsureController(TableGrid));
        };
    }

    private void OnSelectAllChecked(object sender, RoutedEventArgs e)
        => (DataContext as ParametersViewModel)?.SelectAll(true);

    private void OnSelectAllUnchecked(object sender, RoutedEventArgs e)
        => (DataContext as ParametersViewModel)?.SelectAll(false);
}
