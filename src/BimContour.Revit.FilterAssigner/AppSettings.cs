using System;
using System.IO;
using BimContour.Revit.Ui;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.FilterAssigner;

/// <summary>
///     Plugin settings persisted by the shared UI toolkit (window size/state, column widths) plus the
///     global assignment behavior and the presets directory.
/// </summary>
public sealed class AppSettings : UiSettings
{
    /// <summary>The settings payload version written by this build.</summary>
    public const int CurrentSettingsVersion = 1;

    /// <summary>
    ///     The fallback presets location used until the user picks their own.
    /// </summary>
    public static string DefaultPresetsDirectory { get; } = BimContourPaths.ForPlugin("FilterAssigner");

    /// <summary>
    ///     The directory where assignment presets are stored.
    /// </summary>
    public string PresetsDirectory { get; set; } = DefaultPresetsDirectory;

    /// <summary>
    ///     The payload version of this settings file; <c>0</c> means the unversioned format written
    ///     before <see cref="OverwriteExistingValues" /> became enabled by default.
    /// </summary>
    public int SettingsVersion { get; set; }

    /// <summary>
    ///     Whether a parameter that already holds a value is overwritten. On by default: the usual
    ///     assignment run is a re-classification (for example «МОП» → «Служебные помещения»), and
    ///     skipping filled parameters would silently leave the old value. The user can turn it off
    ///     on the settings tab to protect existing data.
    /// </summary>
    public bool OverwriteExistingValues { get; set; } = true;

    /// <summary>
    ///     Whether the configuration stored in a document is restored when the plugin window opens.
    /// </summary>
    public bool RestoreOnOpen { get; set; } = true;

    /// <summary>
    ///     The default scope name. Stored as a string because the settings serializer
    ///     (<c>DataContractJsonSerializer</c> behind <see cref="UiSettings" />) writes enums as numbers;
    ///     the value is validated when the window builds its scope list.
    /// </summary>
    public string DefaultScope { get; set; } = "AllInProject";

    /// <summary>
    ///     The default tolerance of numeric filter rules.
    /// </summary>
    public double DefaultFilterTolerance { get; set; } = 0.0001;

    /// <summary>
    ///     Brings a settings payload written by an older version in line with the current defaults:
    ///     the unversioned file always stored <see cref="OverwriteExistingValues" /> as off (its old
    ///     default), so it is switched on once and the payload is stamped with the current version.
    ///     A user who turns the option off afterwards keeps it off — the file is versioned by then.
    /// </summary>
    public static AppSettings Normalize(AppSettings settings)
    {
        if (settings.SettingsVersion < CurrentSettingsVersion)
        {
            settings.OverwriteExistingValues = true;
            settings.SettingsVersion = CurrentSettingsVersion;
        }

        return settings;
    }
}
