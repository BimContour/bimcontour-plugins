using System.Windows;
using BimContour.Revit.LevelParameter.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.LevelParameter.Views;

/// <summary>
///     The shared view of the «Планы» and «3D» tabs: a template combo and the planned level views
///     with create/open actions. The two tabs share the column widths — the columns are the same.
/// </summary>
public sealed partial class LevelViewsTabView
{
    public LevelViewsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(LevelViewsGrid, "LevelParameterLevelViews", () => store.Load(), s => store.Save((AppSettings)s));
    }

    private void OnSelectAllChecked(object sender, RoutedEventArgs e)
        => (DataContext as LevelViewsTabViewModel)?.SelectAll(true);

    private void OnSelectAllUnchecked(object sender, RoutedEventArgs e)
        => (DataContext as LevelViewsTabViewModel)?.SelectAll(false);
}
