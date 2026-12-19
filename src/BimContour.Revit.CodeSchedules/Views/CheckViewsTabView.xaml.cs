using System.Windows;
using BimContour.Revit.CodeSchedules.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.CodeSchedules.Views;

/// <summary>
///     The «Виды проверки» tab: one planned 3D view per classifier code with create/open actions.
/// </summary>
public sealed partial class CheckViewsTabView
{
    public CheckViewsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(CheckViewsGrid, "CodeSchedulesCheckViews", () => store.Load(), s => store.Save((AppSettings)s));
    }

    private void OnSelectAllChecked(object sender, RoutedEventArgs e)
        => (DataContext as CheckViewsTabViewModel)?.SelectAll(true);

    private void OnSelectAllUnchecked(object sender, RoutedEventArgs e)
        => (DataContext as CheckViewsTabViewModel)?.SelectAll(false);
}
