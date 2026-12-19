using System.Windows;
using BimContour.Revit.SectionParameter.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.SectionParameter.Views;

/// <summary>
///     The «Настройка» tab: target parameter, the form table and the form commands.
/// </summary>
public sealed partial class SetupTabView
{
    public SetupTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(FormsGrid, "SectionParameter", () => store.Load(), s => store.Save((AppSettings)s));
    }

    private void OnSelectAllChecked(object sender, RoutedEventArgs e)
        => (DataContext as SetupTabViewModel)?.SelectAll(true);

    private void OnSelectAllUnchecked(object sender, RoutedEventArgs e)
        => (DataContext as SetupTabViewModel)?.SelectAll(false);
}
