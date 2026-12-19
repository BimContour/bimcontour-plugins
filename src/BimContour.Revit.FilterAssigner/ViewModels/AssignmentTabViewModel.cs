using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Models;
using BimContour.Revit.FilterAssigner.Services;
using BimContour.Revit.FilterAssigner.Views;
using BimContour.Revit.Ui.Core.ElementFilter;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>
///     Represents the data and commands of the «Назначение» tab: the filter builder, the constant
///     assignment rules and the run action.
/// </summary>
public sealed partial class AssignmentTabViewModel : StatusViewModelBase
{
    private readonly RevitTaskExecutor _revit;
    private readonly FilterAssignerEngine _engine;
    private readonly FilterCatalogService _catalog;
    private readonly PresetStore _presets;
    private readonly ProgressWindowService _progress;
    private readonly JsonSettingsStore<AppSettings> _settingsStore;
    private readonly ILogger<AssignmentTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private double _defaultTolerance = ParameterEqualityRule.DefaultTolerance;

    [ObservableProperty] private string _presetName = string.Empty;
    [ObservableProperty] private ScopeOption _selectedScope = ScopeOption.All[0];
    [ObservableProperty] private LogicOption _selectedLogic = LogicOption.All[0];
    [ObservableProperty] private bool _isApplying;

    /// <summary>
    ///     Признак того, что каталог категорий активного документа загружен: от него зависят кнопки
    ///     выбора категорий и «Назначить». Список имён параметров загружается отдельно и эти кнопки
    ///     не блокирует.
    /// </summary>
    [ObservableProperty] private bool _isCatalogReady;

    public IReadOnlyList<ScopeOption> Scopes => ScopeOption.All;

    public IReadOnlyList<FilterOperatorOption> Operators => FilterOperatorOption.All;

    public IReadOnlyList<TargetKindOption> TargetKinds => TargetKindOption.All;

    public IReadOnlyList<LogicOption> Logics => LogicOption.All;

    public ObservableCollection<string> AvailableFilterParameters { get; } = new();

    public ObservableCollection<string> AvailableTargetParameters { get; } = new();

    public ObservableCollection<CategoryCheckItem> IncludedCategories { get; } = new();

    public ObservableCollection<CategoryCheckItem> ExcludedCategories { get; } = new();

    public ObservableCollection<FilterRuleRowViewModel> FilterRules { get; } = new();

    public ObservableCollection<AssignmentRuleRowViewModel> AssignmentRules { get; } = new();

    /// <summary>Raised after an assignment run, carrying the per-preset results to show.</summary>
    public event Action<AssignmentRunResult>? AssignmentCompleted;

    public AssignmentTabViewModel(
        RevitTaskExecutor revit,
        FilterAssignerEngine engine,
        FilterCatalogService catalog,
        PresetStore presets,
        ProgressWindowService progress,
        JsonSettingsStore<AppSettings> settingsStore,
        ILogger<AssignmentTabViewModel> logger)
    {
        _revit = revit;
        _engine = engine;
        _catalog = catalog;
        _presets = presets;
        _progress = progress;
        _settingsStore = settingsStore;
        _logger = logger;

        AssignmentRules.CollectionChanged += OnAssignmentRulesCollectionChanged;
        AssignmentRules.Add(new AssignmentRuleRowViewModel(TargetKindOption.All[0]));
    }

    /// <summary>Binds the view model to the active document and loads the catalogs and defaults.</summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;

        var settings = _settingsStore.Load();
        _defaultTolerance = settings.DefaultFilterTolerance > 0
            ? settings.DefaultFilterTolerance
            : ParameterEqualityRule.DefaultTolerance;
        SelectedScope = ScopeOption.All.FirstOrDefault(option =>
            string.Equals(option.Value.ToString(), settings.DefaultScope, StringComparison.OrdinalIgnoreCase))
            ?? ScopeOption.All[0];

        RefreshCatalogs();
    }

    [RelayCommand]
    private void AddRule() => FilterRules.Add(new FilterRuleRowViewModel(DefaultOperator(), ToleranceText(_defaultTolerance)));

    [RelayCommand]
    private void RemoveRule(FilterRuleRowViewModel? rule)
    {
        if (rule is not null) FilterRules.Remove(rule);
    }

    [RelayCommand]
    private void AddAssignmentRule()
        => AssignmentRules.Add(new AssignmentRuleRowViewModel(TargetKindOption.All[0]));

    [RelayCommand]
    private void RemoveAssignmentRule(AssignmentRuleRowViewModel? rule)
    {
        if (rule is not null) AssignmentRules.Remove(rule);
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        var configuration = BuildConfiguration();
        if (configuration is null) return;

        StartRuns(new[] { configuration }, batch: false);
    }

    private bool CanApply() => !IsApplying && IsCatalogReady && AssignmentRules.Count > 0;

    private bool CanEditCategories() => IsCatalogReady;

    [RelayCommand]
    private void SavePreset()
    {
        try
        {
            var configuration = BuildConfiguration();
            if (configuration is null) return;

            var presets = _presets.Load().ToList();
            var index = presets.FindIndex(preset =>
                string.Equals(preset.Name, configuration.Name, StringComparison.OrdinalIgnoreCase));
            if (index >= 0) presets[index] = configuration;
            else presets.Add(configuration);

            _presets.Save(presets);
            _logger.LogInformation("Пресет «{Name}» сохранён в {Path}", configuration.Name, _presets.FilePath);
            SetStatus($"Пресет «{configuration.Name}» сохранён.", StatusMessageType.Info);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to save the preset.");
            SetStatus($"Не удалось сохранить пресет: {exception.Message}", StatusMessageType.Error);
        }
    }

    private void OnAssignmentRulesCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs args)
    {
        if (args.OldItems is not null)
        {
            foreach (AssignmentRuleRowViewModel row in args.OldItems)
                row.PropertyChanged -= OnAssignmentRulePropertyChanged;
        }

        if (args.NewItems is not null)
        {
            foreach (AssignmentRuleRowViewModel row in args.NewItems)
                row.PropertyChanged += OnAssignmentRulePropertyChanged;
        }

        OnAssignmentRulesChanged();
    }

    private void OnAssignmentRulesChanged()
    {
        ApplyCommand.NotifyCanExecuteChanged();
        RefreshTypeWarning();
    }

    private void OnAssignmentRulePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(AssignmentRuleRowViewModel.TargetKind)) RefreshTypeWarning();
    }

    partial void OnIsApplyingChanged(bool value) => ApplyCommand.NotifyCanExecuteChanged();

    partial void OnIsCatalogReadyChanged(bool value)
    {
        ApplyCommand.NotifyCanExecuteChanged();
        EditIncludedCategoriesCommand.NotifyCanExecuteChanged();
        EditExcludedCategoriesCommand.NotifyCanExecuteChanged();
    }
}
