using BimContour.Revit.SmartContour.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.SmartContour.Views;

/// <summary>
///     The «Размеры» tab: the chain options and the table of planned and created chains.
/// </summary>
public sealed partial class DimensionsTabView
{
    public DimensionsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(
            ResultsGrid,
            SmartContourConstants.DimensionsColumnPrefix,
            () => store.Load(),
            settings => store.Save((AppSettings)settings));

        DataContextChanged += (_, _) =>
        {
            if (DataContext is DimensionsTabViewModel viewModel)
                viewModel.AttachTableFilter(TableFiltering.EnsureController(ResultsGrid));
        };
    }
}
