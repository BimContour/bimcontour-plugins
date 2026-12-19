using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.RoomPurpose;

/// <summary>
///     Plugin settings persisted by the shared UI toolkit (window size/state, column widths). The
///     per-document fill settings live inside the document itself (Extensible Storage, see
///     <c>Services/RoomSettingsStore</c>), not here.
/// </summary>
public sealed class AppSettings : UiSettings
{
    public AppSettings()
    {
        // The rules table is wide; the base default (1800) is too wide for this window.
        WindowWidth = 1000;
    }
}
