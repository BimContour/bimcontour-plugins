using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.UI;
using BimContour.Revit.MullionMerge.Core.Definitions;
using BimContour.Revit.MullionMerge.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.MullionMerge.ViewModels;

/// <summary>Settings tab: project type checklists, multi-bay mode and geometry tolerance.</summary>
public sealed partial class SettingsTabViewModel : StatusViewModelBase
{
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly MullionMergeService _service;
    private readonly ILogger<SettingsTabViewModel> _logger;

    [ObservableProperty] private bool _allowMultiBay = true;
    [ObservableProperty] private string _geometryToleranceText = "1";

    public SettingsTabViewModel(
        JsonSettingsStore<AppSettings> store,
        MullionMergeService service,
        ILogger<SettingsTabViewModel> logger)
    {
        _store = store;
        _service = service;
        _logger = logger;
        LowerPanelSelector = new TypeSelectorViewModel(LowerPanelTypeOptions);
        UpperPanelSelector = new TypeSelectorViewModel(UpperPanelTypeOptions);
        MullionSelector = new TypeSelectorViewModel(MullionTypeOptions);
    }

    public ObservableCollection<MergeTypeOption> LowerPanelTypeOptions { get; } = new();

    public ObservableCollection<MergeTypeOption> UpperPanelTypeOptions { get; } = new();

    public ObservableCollection<MergeTypeOption> MullionTypeOptions { get; } = new();

    public TypeSelectorViewModel LowerPanelSelector { get; }

    public TypeSelectorViewModel UpperPanelSelector { get; }

    public TypeSelectorViewModel MullionSelector { get; }

    public void Initialize(UIApplication uiApplication, AppSettings settings)
    {
        LowerPanelTypeOptions.Clear();
        UpperPanelTypeOptions.Clear();
        MullionTypeOptions.Clear();
        AllowMultiBay = settings.AllowMultiBay;
        GeometryToleranceText = settings.GeometryToleranceMm.ToString("0.###", CultureInfo.CurrentCulture);

        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null)
        {
            SetStatus("Откройте документ Revit — списки типоразмеров формируются из активного документа.", StatusMessageType.Error);
            return;
        }

        try
        {
            var panelTypes = _service.ListCurtainWallPanelTypes(document);
            var mullionTypes = _service.ListCurtainWallMullionTypes(document);
            Populate(LowerPanelTypeOptions, panelTypes, settings.LowerPanelTypePatterns, MergeDefaults.LowerPanelTypePatterns);
            Populate(UpperPanelTypeOptions, panelTypes, settings.UpperPanelTypePatterns, MergeDefaults.UpperPanelTypePatterns);
            Populate(MullionTypeOptions, mullionTypes, settings.MullionTypePatterns, MergeDefaults.MullionTypePatterns);
            SetStatus(
                LowerPanelTypeOptions.Count == 0 || UpperPanelTypeOptions.Count == 0 || MullionTypeOptions.Count == 0
                    ? "В активном документе не найдены все группы типоразмеров для правила."
                    : string.Empty,
                LowerPanelTypeOptions.Count == 0 || UpperPanelTypeOptions.Count == 0 || MullionTypeOptions.Count == 0
                    ? StatusMessageType.Error
                    : StatusMessageType.Info);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "MullionMerge: не удалось получить типоразмеры активного документа для настроек.");
            SetStatus("Не удалось получить типоразмеры документа: " + exception.Message, StatusMessageType.Error);
        }
    }

    private static void Populate(
        ObservableCollection<MergeTypeOption> target,
        IReadOnlyList<CurtainWallTypeInfo> types,
        IReadOnlyList<string>? selectedPatterns,
        IReadOnlyList<string> defaultPatterns)
    {
        target.Clear();
        foreach (var type in types)
        {
            var isSelected = selectedPatterns is not null
                && selectedPatterns.Any(pattern => TypePatternMatcher.Matches(type.Name, pattern));
            target.Add(new MergeTypeOption(type, isSelected));
        }

        if (target.Any(option => option.IsSelected)) return;
        SelectByPatterns(target, defaultPatterns);
    }

    private static void SelectByPatterns(ObservableCollection<MergeTypeOption> target, IReadOnlyList<string> patterns)
    {
        foreach (var option in target)
        {
            option.IsSelected = patterns.Any(pattern => TypePatternMatcher.Matches(option.Name, pattern));
        }
    }

    private static List<string> SelectedNames(ObservableCollection<MergeTypeOption> options)
    {
        return options
            .Where(option => option.IsSelected)
            .Select(option => option.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    [RelayCommand]
    private void Save()
    {
        TrySave();
    }

    [RelayCommand]
    private void Reset()
    {
        SelectByPatterns(LowerPanelTypeOptions, MergeDefaults.LowerPanelTypePatterns);
        SelectByPatterns(UpperPanelTypeOptions, MergeDefaults.UpperPanelTypePatterns);
        SelectByPatterns(MullionTypeOptions, MergeDefaults.MullionTypePatterns);
        AllowMultiBay = MergeDefaults.DefaultAllowMultiBay;
        GeometryToleranceText = MergeDefaults.GeometryToleranceMm.ToString("0.###", CultureInfo.CurrentCulture);
        if (TrySave()) SetStatus("Сохранены значения по умолчанию.", StatusMessageType.Info);
    }

    private bool TrySave()
    {
        var lower = SelectedNames(LowerPanelTypeOptions);
        var upper = SelectedNames(UpperPanelTypeOptions);
        var mullion = SelectedNames(MullionTypeOptions);
        if (lower.Count == 0)
        {
            SetStatus("Отметьте хотя бы один типоразмер остающейся панели (остекления).", StatusMessageType.Error);
            return false;
        }
        if (upper.Count == 0)
        {
            SetStatus("Отметьте хотя бы один типоразмер удаляемой панели (утепления).", StatusMessageType.Error);
            return false;
        }
        if (mullion.Count == 0)
        {
            SetStatus("Отметьте хотя бы один типоразмер скрытого импоста.", StatusMessageType.Error);
            return false;
        }
        if (lower.Intersect(upper, StringComparer.OrdinalIgnoreCase).Any())
        {
            SetStatus("Один и тот же типоразмер панели нельзя одновременно выбрать остающимся и удаляемым.", StatusMessageType.Error);
            return false;
        }

        var toleranceText = (GeometryToleranceText ?? string.Empty).Trim().Replace(',', '.');
        if (!double.TryParse(toleranceText, NumberStyles.Float, CultureInfo.InvariantCulture, out var tolerance)
            || double.IsNaN(tolerance)
            || double.IsInfinity(tolerance)
            || tolerance <= 0)
        {
            SetStatus("Допуск проверки габаритов должен быть числом больше 0, мм.", StatusMessageType.Error);
            return false;
        }

        try
        {
            _ = new MergeRule(lower, upper, mullion, AllowMultiBay, tolerance);
        }
        catch (ArgumentException exception)
        {
            SetStatus("Проверьте правило: " + exception.Message, StatusMessageType.Error);
            return false;
        }

        try
        {
            var settings = _store.Load() ?? new AppSettings();
            settings.LowerPanelTypePatterns = lower;
            settings.UpperPanelTypePatterns = upper;
            settings.MullionTypePatterns = mullion;
            settings.AllowMultiBay = AllowMultiBay;
            settings.GeometryToleranceMm = tolerance;
            settings.SettingsVersion = AppSettings.CurrentSettingsVersion;
            _store.Save(settings);
            GeometryToleranceText = tolerance.ToString("0.###", CultureInfo.CurrentCulture);
            SetStatus("Настройки сохранены.", StatusMessageType.Info);
            return true;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "MullionMerge: не удалось сохранить настройки правила.");
            SetStatus("Не удалось сохранить настройки: " + exception.Message, StatusMessageType.Error);
            return false;
        }
    }
}
