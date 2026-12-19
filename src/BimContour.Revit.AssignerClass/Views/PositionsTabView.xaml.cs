using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.AssignerClass.Views;

/// <summary>
///     The «Позиции» tab: the working-set positions with their descriptions and allowed categories.
/// </summary>
public sealed partial class PositionsTabView
{
    public PositionsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(
            PositionsGrid,
            "AssignerClassPositions",
            () => store.Load(),
            settings => store.Save((AppSettings)settings));
    }
}
