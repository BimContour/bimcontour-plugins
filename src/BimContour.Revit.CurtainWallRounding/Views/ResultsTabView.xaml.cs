using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.CurtainWallRounding.Views;

/// <summary>
///     The «Результаты» tab: the preview of a calculation or the outcome of a rounding run, filtered
///     by the header filters of the table.
/// </summary>
public sealed partial class ResultsTabView
{
    public ResultsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(
            ResultsGrid,
            CurtainWallRoundingConstants.ResultsColumnPrefix,
            () => store.Load(),
            settings => store.Save((AppSettings)settings));
    }
}
