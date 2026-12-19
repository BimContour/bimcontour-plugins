using System.Windows;
using BimContour.Revit.CodeSchedules.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.CodeSchedules.Views;

/// <summary>
///     The «Виды проверки по значениям» tab: one planned 3D view per value of a code's paired
///     parameter list, with the create/open actions.
/// </summary>
public sealed partial class CheckValueViewsTabView
{
    public CheckValueViewsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(CheckValueViewsGrid, "CodeSchedulesCheckValueViews", () => store.Load(), s => store.Save((AppSettings)s));
    }

    private void OnSelectAllChecked(object sender, RoutedEventArgs e)
        => (DataContext as CheckValueViewsTabViewModel)?.SelectAll(true);

    private void OnSelectAllUnchecked(object sender, RoutedEventArgs e)
        => (DataContext as CheckValueViewsTabViewModel)?.SelectAll(false);
}
