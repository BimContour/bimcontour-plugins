using System;
using System.Collections.Generic;
using System.IO;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Core.Serialization;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     Loads and saves assignment presets as a single JSON file in a user-configurable directory, so
///     presets are reusable across documents and sessions. The directory is persisted in the plugin
///     settings; it defaults to <c>C:\Users\Public\Documents\BimContour\FilterAssigner</c>.
/// </summary>
public sealed class PresetStore
{
    private const string FileName = "presets.json";

    private readonly ConfigurationSerializer _serializer;
    private readonly JsonSettingsStore<AppSettings> _settings;

    public PresetStore(ConfigurationSerializer serializer, JsonSettingsStore<AppSettings> settings)
    {
        _serializer = serializer;
        _settings = settings;
    }

    /// <summary>
    ///     The directory the presets are read from and written to.
    /// </summary>
    public string PresetsDirectory
    {
        get
        {
            var configured = _settings.Load().PresetsDirectory;
            return string.IsNullOrWhiteSpace(configured) ? AppSettings.DefaultPresetsDirectory : configured;
        }
    }

    /// <summary>
    ///     The presets file path under <see cref="PresetsDirectory" />.
    /// </summary>
    public string FilePath => Path.Combine(PresetsDirectory, FileName);

    /// <summary>
    ///     Loads the presets, or an empty list when none exist or the file is unreadable.
    /// </summary>
    public IReadOnlyList<AssignmentConfiguration> Load()
    {
        if (!File.Exists(FilePath)) return Array.Empty<AssignmentConfiguration>();

        try
        {
            return _serializer.DeserializeAll(File.ReadAllText(FilePath));
        }
        catch (Exception)
        {
            return Array.Empty<AssignmentConfiguration>();
        }
    }

    /// <summary>
    ///     Writes the presets, creating the directory if needed.
    /// </summary>
    public void Save(IReadOnlyList<AssignmentConfiguration> configurations)
    {
        var directory = PresetsDirectory;
        if (!string.IsNullOrEmpty(directory)) System.IO.Directory.CreateDirectory(directory);

        File.WriteAllText(FilePath, _serializer.SerializeAll(configurations));
    }
}
