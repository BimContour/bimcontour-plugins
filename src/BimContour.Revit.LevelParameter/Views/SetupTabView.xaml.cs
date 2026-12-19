using System.Windows;
using BimContour.Revit.LevelParameter.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.LevelParameter.Views;

/// <summary>
///     The «Настройка» tab: target parameter and the editable level table.
/// </summary>
public sealed partial class SetupTabView
{
    public SetupTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(LevelsGrid, "LevelParameter", () => store.Load(), s => store.Save((AppSettings)s));
    }

    private void OnSelectAllChecked(object sender, RoutedEventArgs e)
        => (DataContext as SetupTabViewModel)?.SelectAll(true);

    private void OnSelectAllUnchecked(object sender, RoutedEventArgs e)
        => (DataContext as SetupTabViewModel)?.SelectAll(false);
}
