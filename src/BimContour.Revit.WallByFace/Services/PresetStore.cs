using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BimContour.Revit.Ui;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.WallByFace.Models;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Loads and saves the named presets of the setup tab as one JSON file next to the plugin settings
///     (<c>C:\Users\Public\Documents\BimContour\WallByFace\presets.json</c>), so a configuration survives
///     documents, sessions and plugin reloads.
/// </summary>
public sealed class PresetStore
{
    /// <summary>The preset library file name inside the plugin data folder.</summary>
    public const string FileName = "presets.json";

    private readonly JsonSettingsStore<PresetLibrary> _store;

    /// <summary>Creates the store.</summary>
    /// <param name="store">The JSON store of the preset library.</param>
    public PresetStore(JsonSettingsStore<PresetLibrary> store)
    {
        _store = store;
    }

    /// <summary>The full path of the preset library, shown in the tab status line.</summary>
    public string FilePath => Path.Combine(
        BimContourPaths.ForPlugin(WallByFaceConstants.SettingsSubfolder),
        FileName);

    /// <summary>Loads the presets, sorted by name; an unreadable file yields an empty list.</summary>
    public IReadOnlyList<WallByFacePreset> Load()
    {
        var library = _store.Load();
        return (library.Presets ?? new List<WallByFacePreset>())
            .Where(preset => !string.IsNullOrWhiteSpace(preset.Name))
            .OrderBy(preset => preset.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Saves a preset under its name, replacing the preset with the same name.</summary>
    /// <param name="name">The preset name.</param>
    /// <param name="settings">The run configuration to store.</param>
    public void SavePreset(string name, AppSettings settings)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0) throw new ArgumentException("The preset name is empty.", nameof(name));

        var presets = Load().ToList();
        var preset = new WallByFacePreset
        {
            Name = trimmed,
            SavedAt = DateTime.Now.ToString("dd.MM.yyyy HH:mm"),
            Settings = settings ?? new AppSettings()
        };

        var existing = presets.FindIndex(item =>
            string.Equals(item.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0) presets[existing] = preset;
        else presets.Add(preset);

        Save(presets);
    }

    /// <summary>Deletes the preset with the given name; an absent name is a no-op.</summary>
    /// <param name="name">The preset name.</param>
    public void Delete(string name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        var presets = Load()
            .Where(preset => !string.Equals(preset.Name, trimmed, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Save(presets);
    }

    private void Save(IReadOnlyList<WallByFacePreset> presets)
    {
        _store.Save(new PresetLibrary { Presets = presets.ToList() });
    }
}
