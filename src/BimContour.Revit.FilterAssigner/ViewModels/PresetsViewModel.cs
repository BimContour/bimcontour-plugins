using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Services;
using BimContour.Revit.Ui.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>
///     Represents the data and commands of the «Пресеты» tab: saved assignment configurations and
///     the directory they are stored in. Checked presets can be applied in one batch run without
///     being loaded into the assignment form.
/// </summary>
public sealed partial class PresetsViewModel : ObservableObject
{
    private readonly PresetStore _presets;
    private readonly JsonSettingsStore<AppSettings> _settings;

    [ObservableProperty] private PresetRowItem? _selectedPreset;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _presetsDirectory = string.Empty;
    [ObservableProperty] private bool _isApplying;

    public ObservableCollection<PresetRowItem> Presets { get; } = new();

    /// <summary>Raised when the user asks to load a preset into the assignment form.</summary>
    public event Action<AssignmentConfiguration>? PresetActivated;

    /// <summary>
    ///     Raised when the user asks to apply several checked presets in one run. The presets keep
    ///     the order of the table, so the run applies them in the order the user sees.
    /// </summary>
    public event Action<IReadOnlyList<AssignmentConfiguration>>? PresetsBatchActivated;

    public PresetsViewModel(PresetStore presets, JsonSettingsStore<AppSettings> settings)
    {
        _presets = presets;
        _settings = settings;
        _presetsDirectory = presets.PresetsDirectory;
    }

    /// <summary>Whether at least one preset is checked.</summary>
    public bool HasSelectedPresets => Presets.Any(preset => preset.IsSelected);

    /// <summary>The number of checked presets, shown next to the batch action.</summary>
    public int SelectedPresetsCount => Presets.Count(preset => preset.IsSelected);

    /// <summary>The localized label of an assignment scope shown in the presets table.</summary>
    public static string ScopeLabel(AssignmentScope scope) => scope switch
    {
        AssignmentScope.AllInProject => "Все в проекте",
        AssignmentScope.ActiveView => "Активный вид",
        _ => scope.ToString()
    };

    /// <summary>A one-line summary of the assignment rules: «parameter = value» pairs.</summary>
    public static string RulesSummary(AssignmentConfiguration configuration)
    {
        var rules = configuration.Rules.Select(rule => $"{rule.TargetParameterName} = {rule.ConstantValue}");
        var summary = string.Join("; ", rules);
        var typeCount = configuration.Rules.Count(rule => rule.TargetKind == TargetKind.Type);
        return typeCount > 0 ? $"{summary} (в тип: {typeCount})" : summary;
    }

    /// <summary>The category and rule counts of the filter, or «Все элементы» when unrestricted.</summary>
    public static string FilterSummary(AssignmentConfiguration configuration)
    {
        if (configuration.Filter.IsEmpty) return "Все элементы";

        var categoryCount = configuration.Filter.CategoryKeys.Count;
        var ruleCount = configuration.Filter.Rules.Count;
        return $"Категорий: {categoryCount}, правил: {ruleCount}";
    }

    public void Initialize()
    {
        // The directory is owned by the settings store: re-read it on every open so a change made
        // on the settings tab is picked up without a plugin restart.
        PresetsDirectory = _presets.PresetsDirectory;
        Reload();
    }

    [RelayCommand]
    private void Reload()
    {
        // The rows are rebuilt, not refreshed: detach the old ones, or their check events keep this
        // view model alive and the command state is notified for rows no longer on screen.
        foreach (var preset in Presets) preset.PropertyChanged -= OnPresetPropertyChanged;

        Presets.Clear();
        foreach (var configuration in _presets.Load().OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
        {
            var preset = new PresetRowItem(configuration);
            preset.PropertyChanged += OnPresetPropertyChanged;
            Presets.Add(preset);
        }

        OnSelectedPresetsChanged();
    }

    [RelayCommand]
    private void LoadSelected()
    {
        if (SelectedPreset is null) return;

        var configuration = SelectedPreset.Configuration;
        PresetActivated?.Invoke(configuration);
        StatusMessage = $"Пресет «{configuration.Name}» загружен.";
    }

    /// <summary>
    ///     Applies every checked preset in one run, in the table order, without loading them into the
    ///     assignment form. A preset the engine refuses does not stop the others.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanApplySelectedPresets))]
    private void ApplySelectedPresets()
    {
        var configurations = Presets
            .Where(preset => preset.IsSelected)
            .Select(preset => preset.Configuration)
            .ToList();
        if (configurations.Count == 0) return;

        StatusMessage = $"Назначение пресетов: {configurations.Count}…";
        PresetsBatchActivated?.Invoke(configurations);
    }

    private bool CanApplySelectedPresets() => HasSelectedPresets && !IsApplying;

    [RelayCommand]
    private void SelectAllPresets()
    {
        foreach (var preset in Presets) preset.IsSelected = true;
    }

    [RelayCommand]
    private void ClearPresetSelection()
    {
        foreach (var preset in Presets) preset.IsSelected = false;
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        // Checked rows win: they are what the user prepared for a batch action. The focused row is
        // the fallback, so the familiar single-row deletion still works without checking anything.
        var deleted = Presets.Where(preset => preset.IsSelected).ToList();
        if (deleted.Count == 0)
        {
            if (SelectedPreset is null) return;
            deleted.Add(SelectedPreset);
        }

        var deletedNames = new HashSet<string>(deleted.Select(preset => preset.Name), StringComparer.OrdinalIgnoreCase);
        _presets.Save(_presets.Load()
            .Where(configuration => !deletedNames.Contains(configuration.Name))
            .ToList());
        Reload();
        StatusMessage = deleted.Count == 1
            ? $"Пресет «{deleted[0].Name}» удалён."
            : $"Удалено пресетов: {deleted.Count}.";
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

        PresetsDirectory = _presets.PresetsDirectory;
        Reload();
        StatusMessage = "Каталог пресетов сохранён.";
    }

    private void OnPresetPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(PresetRowItem.IsSelected)) OnSelectedPresetsChanged();
    }

    private void OnSelectedPresetsChanged()
    {
        ApplySelectedPresetsCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasSelectedPresets));
        OnPropertyChanged(nameof(SelectedPresetsCount));
    }

    partial void OnIsApplyingChanged(bool value) => ApplySelectedPresetsCommand.NotifyCanExecuteChanged();
}
