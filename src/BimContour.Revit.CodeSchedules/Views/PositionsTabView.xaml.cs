using System.Windows;
using BimContour.Revit.CodeSchedules.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.CodeSchedules.Views;

/// <summary>
///     The «Спецификации кодов» tab: the classifier table location, the per-code position rows and the creation
///     run.
/// </summary>
public sealed partial class PositionsTabView
{
    public PositionsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(PositionsGrid, "CodeSchedulesPositions", () => store.Load(), s => store.Save((AppSettings)s));
    }

    private void OnSelectAllChecked(object sender, RoutedEventArgs e)
        => (DataContext as PositionsTabViewModel)?.SelectAll(true);

    private void OnSelectAllUnchecked(object sender, RoutedEventArgs e)
        => (DataContext as PositionsTabViewModel)?.SelectAll(false);
}
