using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.FilterAssigner.Views;

/// <summary>
///     Represents the «Пресеты» tab content: saved assignment configurations.
/// </summary>
public sealed partial class PresetsView
{
    public PresetsView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        // Column widths are keyed by column index: the checkbox column inserted before «Имя»
        // shifted the indexes, so the old key's first width (the frozen «Имя» column, ~567 px in a
        // wide window) would restore onto the 40 px checkbox column and make it huge.
        ColumnWidthsPersistence.Track(PresetsGrid, "FilterAssignerPresetsV2", () => store.Load(), s => store.Save((AppSettings)s));
    }
}
