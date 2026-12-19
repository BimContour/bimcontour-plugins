using System.Windows;
using BimContour.Revit.CodeSchedules.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.CodeSchedules.Views;

/// <summary>
///     The «Спецификации категорий» tab: one category schedule per unique Revit category of the
///     loaded classifier table with its parameter list and the create/open actions.
/// </summary>
public sealed partial class CategorySchedulesTabView
{
    public CategorySchedulesTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(CategorySchedulesGrid, "CodeSchedulesCategories", () => store.Load(), s => store.Save((AppSettings)s));
    }

    private void OnSelectAllChecked(object sender, RoutedEventArgs e)
        => (DataContext as CategorySchedulesTabViewModel)?.SelectAll(true);

    private void OnSelectAllUnchecked(object sender, RoutedEventArgs e)
        => (DataContext as CategorySchedulesTabViewModel)?.SelectAll(false);
}
