using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ParameterManager.Views;

/// <summary>
///     Represents the «Пресеты» tab content: saved transfer operations.
/// </summary>
public sealed partial class PresetsView
{
    public PresetsView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(PresetsGrid, "ParameterManagerPresets", () => store.Load(), s => store.Save((AppSettings)s));
    }
}
