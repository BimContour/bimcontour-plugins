using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ElementArea;

/// <summary>
///     The user settings of the module, persisted by the shared UI toolkit (window size/state and
///     column widths) plus the run configuration: the selection switch and the parameter the area is
///     written to.
/// </summary>
public sealed class AppSettings : UiSettings
{
    public AppSettings()
    {
        // Таблице результатов нужна ширина на четыре колонки и блок параметра без горизонтальной прокрутки.
        WindowWidth = 860;
    }

    /// <summary>
    ///     Whether the last run counted the current model selection instead of the default cladding
    ///     filter. Kept between sessions so a user who works with selections does not re-check the
    ///     box on every open.
    /// </summary>
    public bool OnlySelected { get; set; }

    /// <summary>The instance parameter the computed area is written to.</summary>
    public string ParameterName { get; set; } = ElementAreaConstants.DefaultParameterName;

    /// <summary>
    ///     Whether a missing project parameter is created and bound to the categories of the counted
    ///     elements.
    /// </summary>
    public bool CreateProjectParameter { get; set; } = true;

    /// <summary>
    ///     Fills the values a settings file written by an older build may lack. Only missing values are
    ///     replaced: an empty parameter name is kept and resolved to the module default at run time.
    /// </summary>
    /// <param name="settings">The loaded settings.</param>
    public static AppSettings Normalize(AppSettings settings)
    {
        settings.ParameterName ??= ElementAreaConstants.DefaultParameterName;
        return settings;
    }
}
