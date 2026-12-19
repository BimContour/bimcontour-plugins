using System;
using System.IO;
using BimContour.Revit.CodeSchedules.Core.SemanticModel;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     Holds the semantic model loaded into the current plugin session and remembers its file path
///     in the plugin settings. The «Новые спецификации» page and all its tabs read the model from
///     this single place, so loading the model once enables the matrix and the specification tabs.
/// </summary>
public sealed class SemanticModelService
{
    private readonly ReportModelReader _reader;
    private readonly JsonSettingsStore<AppSettings> _settingsStore;

    public SemanticModelService(ReportModelReader reader, JsonSettingsStore<AppSettings> settingsStore)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
    }

    /// <summary>Raised after a model was loaded, on the thread that loaded it (the UI thread).</summary>
    public event EventHandler? ModelChanged;

    /// <summary>The loaded model, or <see langword="null" /> when the page has no model yet.</summary>
    public ReportModel? Model { get; private set; }

    /// <summary>The path the current model was read from.</summary>
    public string ModelPath { get; private set; } = string.Empty;

    /// <summary>Whether a model is loaded.</summary>
    public bool HasModel => Model is not null;

    /// <summary>
    ///     Reads the model from the file, stores its path in the settings and raises
    ///     <see cref="ModelChanged" />. The previous model stays loaded when reading fails.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is not a valid report model.</exception>
    public ReportModel Load(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Путь к семантической модели не задан.", nameof(filePath));

        var model = _reader.Read(filePath);

        Model = model;
        ModelPath = filePath;
        SavePath(filePath);

        ModelChanged?.Invoke(this, EventArgs.Empty);
        return model;
    }

    /// <summary>
    ///     Loads the model path remembered in the settings when the file still exists. Returns
    ///     <see langword="null" /> when there is nothing to load; a missing file is not an error.
    /// </summary>
    public ReportModel? LoadFromSettings()
    {
        var path = _settingsStore.Load().SemanticModelPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;

        return Load(path);
    }

    private void SavePath(string filePath)
    {
        try
        {
            var settings = _settingsStore.Load();
            settings.SemanticModelPath = filePath;
            _settingsStore.Save(settings);
        }
        catch (Exception)
        {
            // Remembering the path is best-effort: the model itself is already loaded.
        }
    }
}
