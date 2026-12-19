using System;
using System.IO;
using BimContour.Revit.Ui;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ParameterManager;

/// <summary>
///     Plugin settings persisted by the shared UI toolkit (window size/state, column widths) plus the
///     presets directory.
/// </summary>
public sealed class AppSettings : UiSettings
{
    /// <summary>
    ///     The fallback presets location used until the user picks their own.
    /// </summary>
    public static string DefaultPresetsDirectory { get; } = BimContourPaths.ForPlugin("ParameterManager");

    /// <summary>
    ///     The directory where transfer-operation presets are stored.
    /// </summary>
    public string PresetsDirectory { get; set; } = DefaultPresetsDirectory;
}
