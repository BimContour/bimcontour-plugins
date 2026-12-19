using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.RailingFlip;

/// <summary>
///     The user settings of the module, persisted by the shared UI toolkit: window size/state and
///     column widths. The plugin has no other run configuration — it always acts on the captured
///     selection shown in the table.
/// </summary>
public sealed class AppSettings : UiSettings
{
    public AppSettings()
    {
        // Шесть колонок таблицы должны помещаться в стартовую ширину окна без горизонтальной прокрутки.
        WindowWidth = 1040;
    }
}
