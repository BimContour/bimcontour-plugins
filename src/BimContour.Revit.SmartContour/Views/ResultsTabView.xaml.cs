using BimContour.Revit.SmartContour.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.SmartContour.Views;

/// <summary>
///     The «Результаты» tab: the contour lines of the last run, filtered by the header filters.
/// </summary>
public sealed partial class ResultsTabView
{
    public ResultsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(
            ResultsGrid,
            SmartContourConstants.ResultsColumnPrefix,
            () => store.Load(),
            settings => store.Save((AppSettings)settings));

        DataContextChanged += (_, _) =>
        {
            if (DataContext is ResultsTabViewModel viewModel)
                viewModel.AttachTableFilter(TableFiltering.EnsureController(ResultsGrid));
        };
    }
}
