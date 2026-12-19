using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BimContour.Revit.ParameterManager.Core.Definitions;
using BimContour.Revit.ParameterManager.Services;
using BimContour.Revit.Ui.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BimContour.Revit.ParameterManager.ViewModels;

/// <summary>
///     Represents the data and commands of the «Пресеты» tab: saved transfer operations and the
///     directory they are stored in.
/// </summary>
public sealed partial class PresetsViewModel : ObservableObject
{
    private readonly PresetStore _presets;
    private readonly JsonSettingsStore<AppSettings> _settings;

    [ObservableProperty] private PresetRowItem? _selectedPreset;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _presetsDirectory = string.Empty;

    public ObservableCollection<PresetRowItem> Presets { get; } = new();

    /// <summary>Raised when the user asks to load a preset into the transfer form.</summary>
    public event Action<TransferOperation>? PresetActivated;

    public PresetsViewModel(PresetStore presets, JsonSettingsStore<AppSettings> settings)
    {
        _presets = presets;
        _settings = settings;
        _presetsDirectory = presets.PresetsDirectory;
    }

    /// <summary>The localized label of a transfer mode shown in the presets table.</summary>
    public static string ModeLabel(TransferMode mode) => mode switch
    {
        TransferMode.ParameterToParameter => "Параметр → параметр",
        TransferMode.HostToNested => "Основной → вложенные",
        _ => mode.ToString()
    };

    /// <summary>The localized label of a scope kind shown in the presets table.</summary>
    public static string ScopeLabel(ScopeKind kind) => kind switch
    {
        ScopeKind.AllInProject => "Все в проекте",
        ScopeKind.ActiveView => "Активный вид",
        ScopeKind.ByFilter => "Фильтр",
        _ => kind.ToString()
    };

    /// <summary>
    ///     A one-line summary of the transferred parameters: «A → B» pairs in parameter-to-parameter
    ///     mode, plain names in host-to-nested mode.
    /// </summary>
    public static string ParametersSummary(TransferOperation operation)
    {
        var names = operation.Mode == TransferMode.ParameterToParameter
            ? operation.Parameters.Select(parameter => $"{parameter.Source.Name} → {parameter.Target.Name}")
            : operation.Parameters.Select(parameter => parameter.Source.Name);
        return string.Join("; ", names);
    }

    public void Initialize() => Reload();

    [RelayCommand]
    private void Reload()
    {
        Presets.Clear();
        foreach (var operation in _presets.Load().OrderBy(operation => operation.Name, StringComparer.OrdinalIgnoreCase))
            Presets.Add(new PresetRowItem(operation));
    }

    [RelayCommand]
    private void LoadSelected()
    {
        if (SelectedPreset is null) return;

        var operation = SelectedPreset.Operation;
        PresetActivated?.Invoke(operation);
        StatusMessage = $"Пресет «{operation.Name}» загружен.";
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedPreset is null) return;

        var name = SelectedPreset.Operation.Name;
        _presets.Save(_presets.Load().Where(operation => operation.Name != name).ToList());
        Reload();
        StatusMessage = $"Пресет «{name}» удалён.";
    }

    [RelayCommand]
    private void Browse()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Выберите каталог хранения пресетов"
        };

        if (Directory.Exists(PresetsDirectory))
            dialog.SelectedPath = PresetsDirectory;

        if (dialog.ShowDialog() == DialogResult.OK)
            PresetsDirectory = dialog.SelectedPath;
    }

    [RelayCommand]
    private void SaveDirectory()
    {
        var settings = _settings.Load();
        settings.PresetsDirectory = PresetsDirectory;
        _settings.Save(settings);

        Reload();
        StatusMessage = "Каталог пресетов сохранён.";
    }
}
