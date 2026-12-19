using System;
using System.Collections.Generic;
using BimContour.Revit.ModelInitializator.Core.Definitions;
using BimContour.Revit.Ui;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ModelInitializator;

/// <summary>
///     User settings persisted by the add-in.
/// </summary>
public sealed class AppSettings : UiSettings
{
    /// <summary>
    ///     The fallback library location used until the user picks their own.
    /// </summary>
    public static string DefaultLibraryPath { get; } = BimContourPaths.ForPlugin("ModelInitializator");

    public string LibraryPath { get; set; } = DefaultLibraryPath;

    /// <summary>
    ///     The shared parameter file (ФОП, <c>.txt</c>) used by the parameters tab.
    /// </summary>
    public string SharedParameterFilePath { get; set; } = string.Empty;

    /// <summary>
    ///     The persisted target group (where a shared parameter lands in the element properties) keyed by
    ///     parameter GUID.
    /// </summary>
    public Dictionary<string, ParameterTargetGroup> ParameterGroups { get; set; } = new();
}
