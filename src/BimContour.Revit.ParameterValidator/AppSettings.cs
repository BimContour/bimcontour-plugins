using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ParameterValidator;

/// <summary>
///     Plugin settings persisted by the shared UI toolkit (window size/state, column widths). The
///     per-document validation settings live inside the document itself (Extensible Storage, see
///     <c>Services/ValidationSettingsStore</c>), not here.
/// </summary>
public sealed class AppSettings : UiSettings
{
    public AppSettings()
    {
        // The report tab pairs charts with a wide element table.
        WindowWidth = 1100;
    }
}
