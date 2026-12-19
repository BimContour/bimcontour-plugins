using System;
using System.Collections.Generic;
using BimContour.Revit.WallByFace;

namespace BimContour.Revit.WallByFace.Models;

/// <summary>
///     One saved preset of the setup tab: the user-visible name, the moment it was saved and the whole
///     run configuration. The settings are stored as the plugin's <see cref="AppSettings" /> minus the
///     window-only fields, which are simply ignored when a preset is applied.
/// </summary>
public sealed class WallByFacePreset
{
    /// <summary>The user-visible preset name; unique in the preset library.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The moment the preset was saved, as a ready-to-show local string.</summary>
    public string SavedAt { get; set; } = string.Empty;

    /// <summary>The saved run configuration.</summary>
    public AppSettings Settings { get; set; } = new();
}

/// <summary>The serialized list of presets stored in <c>presets.json</c>.</summary>
public sealed class PresetLibrary
{
    /// <summary>The saved presets.</summary>
    public List<WallByFacePreset> Presets { get; set; } = new();
}
