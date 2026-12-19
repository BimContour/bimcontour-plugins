using System.Windows;
using BimContour.Revit.ModelInitializator.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.ModelInitializator.Views;

/// <summary>
///     The template-files tab: lists the .rvt/.rte files of the library's «Файлы-шаблоны» folder and
///     loads everything they contain into the model. The data comes from a
///     <see cref="TemplateFilesViewModel" />.
/// </summary>
public sealed partial class TemplateFilesView
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="TemplateFilesView" /> class.
    /// </summary>
    public TemplateFilesView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(TableGrid, "TemplateFiles", () => store.Load(), s => store.Save((AppSettings)s));
    }

    private void OnSelectAllChecked(object sender, RoutedEventArgs e)
        => (DataContext as TemplateFilesViewModel)?.SelectAll(true);

    private void OnSelectAllUnchecked(object sender, RoutedEventArgs e)
        => (DataContext as TemplateFilesViewModel)?.SelectAll(false);
}
