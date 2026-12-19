using System.Windows;
using BimContour.Revit.LevelParameter.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.LevelParameter.Views;

/// <summary>
///     The «Виды для проверки» tab: one planned 3D view per included level with create/open
///     actions.
/// </summary>
public sealed partial class CheckViewsTabView
{
    public CheckViewsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(CheckViewsGrid, "LevelParameterCheckViews", () => store.Load(), s => store.Save((AppSettings)s));
    }

    private void OnSelectAllChecked(object sender, RoutedEventArgs e)
        => (DataContext as CheckViewsTabViewModel)?.SelectAll(true);

    private void OnSelectAllUnchecked(object sender, RoutedEventArgs e)
        => (DataContext as CheckViewsTabViewModel)?.SelectAll(false);
}
