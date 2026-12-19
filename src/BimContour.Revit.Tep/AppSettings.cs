using BimContour.Revit.Tep.Core.Settings;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.Tep;

/// <summary>
///     User settings of «ТЭП»: the window size and the table column widths come from
///     <see cref="UiSettings" />, the calculation settings of the Core live in <see cref="Tep" />.
///     Persisted as <c>settings.json</c> in the plugin's data folder.
/// </summary>
public sealed class AppSettings : UiSettings
{
    /// <summary>Creates the settings with the default window size of the «ТЭП» window.</summary>
    public AppSettings()
    {
        WindowWidth = 1280;
        WindowHeight = 760;
    }

    /// <summary>The ТЭП calculation settings: parameter names, the parking category and the linked-documents mode.</summary>
    public TepSettings Tep { get; set; } = new();

    /// <summary>
    ///     Fills the values missing from an older or hand-edited settings file: the nested ТЭП
    ///     settings are never <see langword="null" /> and the dictionaries the window persists are
    ///     initialized before the window writes them.
    /// </summary>
    /// <param name="settings">The settings loaded from the store.</param>
    /// <returns>The same settings object, normalized.</returns>
    public static AppSettings Normalize(AppSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        settings.Tep ??= new TepSettings();
        settings.Tep.Normalize();
        settings.ColumnWidths ??= new Dictionary<string, double>();
        settings.TabWindowStates ??= new Dictionary<string, TabWindowState>();
        return settings;
    }
}
