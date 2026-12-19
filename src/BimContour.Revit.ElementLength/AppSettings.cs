using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ElementLength;

/// <summary>
///     Plugin settings persisted by the shared UI toolkit (window size/state, column widths) plus
///     the restore-on-open behavior. The per-document grouping settings live inside the document
///     itself (Extensible Storage, see <c>Services/ElementLengthSettingsStore</c>), not here.
/// </summary>
public sealed class AppSettings : UiSettings
{
    public AppSettings()
    {
        // The groups table needs the extra width for its seven columns.
        WindowWidth = 1100;
    }

    /// <summary>
    ///     Whether the settings stored in a document (categories, parameter, assigned masses) are
    ///     restored when the plugin window opens.
    /// </summary>
    public bool RestoreOnOpen { get; set; } = true;
}
