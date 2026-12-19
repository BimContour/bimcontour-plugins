using System;
using System.Collections.ObjectModel;
using System.Linq;
using BimContour.Revit.WallByFace.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>
///     The «Пресеты» tab: named snapshots of the whole setup form — filter categories and rules, target
///     category, wall type and level, face or edge rule, the parameter transfer and the «Контур стен»
///     setup. Saving writes the current form state to <c>presets.json</c>; loading applies a preset back
///     to the setup tabs.
/// </summary>
public sealed partial class PresetsTabViewModel : ObservableObject
{
    private readonly PresetStore _store;
    private readonly SetupTabViewModel _setup;
    private readonly ContourTabViewModel _contour;

    [ObservableProperty]
    private string _presetName = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private PresetRowViewModel? _selectedPreset;

    /// <summary>Creates the presets tab.</summary>
    /// <param name="store">The preset library on disk.</param>
    /// <param name="setup">The setup tab the presets are taken from and applied to.</param>
    /// <param name="contour">The «Контур стен» tab: its setup is a part of the same preset.</param>
    public PresetsTabViewModel(PresetStore store, SetupTabViewModel setup, ContourTabViewModel contour)
    {
        _store = store;
        _setup = setup;
        _contour = contour;
    }

    /// <summary>The saved presets, sorted by name.</summary>
    public ObservableCollection<PresetRowViewModel> Presets { get; } = new();

    /// <summary>Raised when a preset was applied, so the window can switch to the setup tab.</summary>
    public event Action? PresetLoaded;

    /// <summary>The file the presets are stored in, shown in the status line.</summary>
    public string PresetFilePath => _store.FilePath;

    /// <summary>Reloads the preset library from disk; called every time the window is shown.</summary>
    public void Initialize()
    {
        Reload();
        StatusMessage = "Пресетов: " + Presets.Count + ". Файл: " + PresetFilePath;
    }

    /// <summary>Saves the live setup form as a preset under the entered name.</summary>
    [RelayCommand]
    private void SaveCurrent()
    {
        var name = PresetName.Trim();
        if (name.Length == 0)
        {
            StatusMessage = "Введите имя пресета.";
            return;
        }

        var settings = new AppSettings();
        _setup.ApplyTo(settings);
        _contour.ApplyTo(settings);

        try
        {
            _store.SavePreset(name, settings);
        }
        catch (Exception exception)
        {
            StatusMessage = "Не удалось сохранить пресет: " + exception.Message;
            return;
        }

        Reload();
        SelectedPreset = Presets.FirstOrDefault(preset =>
            string.Equals(preset.Name, name, StringComparison.OrdinalIgnoreCase));
        StatusMessage = "Пресет «" + name + "» сохранён.";
    }

    /// <summary>Applies the selected preset to the setup tab.</summary>
    [RelayCommand]
    private void LoadSelected()
    {
        if (SelectedPreset is null)
        {
            StatusMessage = "Выберите пресет в таблице.";
            return;
        }

        _setup.ApplyPreset(SelectedPreset.Settings);
        _contour.ApplyPreset(SelectedPreset.Settings);
        PresetName = SelectedPreset.Name;
        StatusMessage = "Пресет «" + SelectedPreset.Name + "» загружен в «Настройку».";
        PresetLoaded?.Invoke();
    }

    /// <summary>Deletes the selected preset from the library.</summary>
    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedPreset is null)
        {
            StatusMessage = "Выберите пресет в таблице.";
            return;
        }

        var name = SelectedPreset.Name;
        try
        {
            _store.Delete(name);
        }
        catch (Exception exception)
        {
            StatusMessage = "Не удалось удалить пресет: " + exception.Message;
            return;
        }

        Reload();
        StatusMessage = "Пресет «" + name + "» удалён.";
    }

    /// <summary>Re-reads the preset library from disk.</summary>
    [RelayCommand]
    private void Reload()
    {
        Presets.Clear();
        try
        {
            foreach (var preset in _store.Load()) Presets.Add(new PresetRowViewModel(preset));
        }
        catch (Exception exception)
        {
            StatusMessage = "Не удалось прочитать пресеты: " + exception.Message;
            return;
        }

        SelectedPreset = null;
    }
}
