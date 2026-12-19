using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.SectionParameter;

/// <summary>
///     Plugin settings persisted by the shared UI toolkit (window size/state, column widths). The
///     per-document fill settings live inside the document itself (Extensible Storage, see
///     <c>Services/SectionSettingsStore</c>), not here.
/// </summary>
public sealed class AppSettings : UiSettings
{
    public AppSettings()
    {
        // The results tab needs the extra width for its columns; the base default (1800) is too
        // wide for this window.
        WindowWidth = 900;
    }
}
