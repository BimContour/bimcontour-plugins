using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.ParameterManager.Core.Definitions;
using BimContour.Revit.ParameterManager.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ParameterManager.ViewModels;

/// <summary>
///     Represents the data and commands of the «Основное» tab: the transfer form, the parameter rows
///     and the element filter builder.
/// </summary>
public sealed partial class TransferViewModel : StatusViewModelBase
{
    private static readonly TransferModeOption[] ModeOptions =
    [
        new TransferModeOption("Перенос из одного параметра в другой", TransferMode.ParameterToParameter),
        new TransferModeOption("Перенос из основного элемента во вложенные", TransferMode.HostToNested)
    ];

    private static readonly ScopeKindOption[] ScopeOptions =
    [
        new ScopeKindOption("Все в проекте", ScopeKind.AllInProject),
        new ScopeKindOption("Активный вид", ScopeKind.ActiveView),
        new ScopeKindOption("Фильтровать", ScopeKind.ByFilter)
    ];

    private static readonly ElementFilterOperatorOption[] OperatorOptions =
    [
        new ElementFilterOperatorOption("Содержит", ElementFilterOperator.Contains),
        new ElementFilterOperatorOption("Не содержит", ElementFilterOperator.NotContains),
        new ElementFilterOperatorOption("Равно", ElementFilterOperator.Equals),
        new ElementFilterOperatorOption("Начинается с", ElementFilterOperator.BeginsWith),
        new ElementFilterOperatorOption("Заканчивается на", ElementFilterOperator.EndsWith)
    ];

    private readonly RevitTaskExecutor _revit;
    private readonly ParameterTransferEngine _engine;
    private readonly PresetStore _presets;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<TransferViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    [ObservableProperty] private string _presetName = string.Empty;

    [ObservableProperty] private TransferModeOption _selectedMode = ModeOptions[0];
    [ObservableProperty] private ScopeKindOption _selectedScope = ScopeOptions[0];
    [ObservableProperty] private bool _isApplying;

    public IReadOnlyList<TransferModeOption> Modes => ModeOptions;

    public IReadOnlyList<ScopeKindOption> Scopes => ScopeOptions;

    public IReadOnlyList<ElementFilterOperatorOption> Operators => OperatorOptions;

    public ObservableCollection<string> AvailableParameters { get; } = new();

    /// <summary>The short list offered by the filter rule builder: project parameters plus the basics.</summary>
    public ObservableCollection<string> FilterParameters { get; } = new();

    public ObservableCollection<ParameterRowViewModel> Parameters { get; } = new();
    public ObservableCollection<CategoryCheckItem> Categories { get; } = new();
    public ObservableCollection<FilterRuleViewModel> FilterRules { get; } = new();

    /// <summary>Whether the selected mode is host-to-nested (one parameter instead of two).</summary>
    public bool IsHostToNested => SelectedMode.Value == TransferMode.HostToNested;

    /// <summary>Whether the source/target parameter pair is shown (parameter-to-parameter mode).</summary>
    public bool ShowSecondParameter => !IsHostToNested;

    /// <summary>Whether the filter builder is shown (scope «Фильтровать»).</summary>
    public bool ShowFilter => SelectedScope.Value == ScopeKind.ByFilter;

    /// <summary>Raised after a transfer has been applied, carrying the result to show.</summary>
    public event Action<TransferResult>? TransferCompleted;

    public TransferViewModel(
        RevitTaskExecutor revit,
        ParameterTransferEngine engine,
        PresetStore presets,
        ProgressWindowService progress,
        ILogger<TransferViewModel> logger)
    {
        _revit = revit;
        _engine = engine;
        _presets = presets;
        _progress = progress;
        _logger = logger;

        Parameters.Add(new ParameterRowViewModel());
    }

    partial void OnSelectedModeChanged(TransferModeOption value)
    {
        OnPropertyChanged(nameof(IsHostToNested));
        OnPropertyChanged(nameof(ShowSecondParameter));
    }

    partial void OnSelectedScopeChanged(ScopeKindOption value)
    {
        OnPropertyChanged(nameof(ShowFilter));
    }

    partial void OnIsApplyingChanged(bool value) => ApplyCommand.NotifyCanExecuteChanged();

    /// <summary>
    ///     Binds the view model to the active document and refreshes the parameter and category lists.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;
        RefreshParameters();
        RefreshCategories();
    }

    /// <summary>
    ///     Applies a saved preset into the form fields.
    /// </summary>
    public void ApplyOperation(TransferOperation operation)
    {
        PresetName = operation.Name;
        SelectedMode = ModeOptions.First(mode => mode.Value == operation.Mode);
        SelectedScope = ScopeOptions.First(scope => scope.Value == operation.Scope.Kind);

        Parameters.Clear();
        foreach (var parameter in operation.Parameters)
            Parameters.Add(new ParameterRowViewModel
            {
                Source = parameter.Source.Name,
                Target = parameter.Target.Name,
                IsSourceTypeParameter = parameter.SourceFromType
            });

        FilterRules.Clear();
        foreach (var category in Categories) category.IsSelected = false;

        if (operation.Scope.Filter is { } filter)
        {
            foreach (var category in Categories)
                category.IsSelected = filter.Categories.Contains(category.BuiltInName);

            foreach (var rule in filter.Rules)
                FilterRules.Add(new FilterRuleViewModel
                {
                    ParameterName = rule.ParameterName,
                    Operator = rule.Operator,
                    Value = rule.Value
                });
        }
    }

    [RelayCommand]
    private void AddParameter() => Parameters.Add(new ParameterRowViewModel());

    [RelayCommand]
    private void RemoveParameter(ParameterRowViewModel? row)
    {
        if (row is not null && Parameters.Count > 1) Parameters.Remove(row);
    }

    [RelayCommand]
    private void AddRule() => FilterRules.Add(new FilterRuleViewModel());

    [RelayCommand]
    private void RemoveRule(FilterRuleViewModel? rule)
    {
        if (rule is not null) FilterRules.Remove(rule);
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        var operation = BuildOperation();
        if (operation is null || _uiApplication is null) return;

        var uiApplication = _uiApplication;
        _logger.LogInformation("Запуск переноса «{Name}» из окна.", operation.Name);
        IsApplying = true;
        _progress.Show("Перенос значений параметров", uiApplication.MainWindowHandle);

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument.Document;
                var result = _engine.Apply(document, operation, _progress.Report);

                _dispatcher.InvokeIfNeeded(() =>
                {
                    var summary = $"Применено: {result.AppliedCount}, без изменений: {result.NoChangeCount}, " +
                                  $"пропущено: {result.SkippedCount}, ошибок: {result.FailedCount}.";

                    // The transfer itself is already applied: a failure to update the results
                    // table must not be reported as a failed transfer.
                    try
                    {
                        SetStatus(summary, StatusMessageType.Info);
                        TransferCompleted?.Invoke(result);
                    }
                    catch (Exception exception)
                    {
                        _logger.LogError(exception, "Failed to update the results table after the transfer.");
                        SetStatus($"{summary} Не удалось обновить таблицу результатов: {exception.Message}", StatusMessageType.Error);
                    }
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to apply the parameter transfer.");
                _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось применить перенос: {exception.Message}", StatusMessageType.Error));
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsApplying = false);
            }
        });
    }

    /// <summary>
    ///     Blocks a second run while the first one is still queued or executing.
    /// </summary>
    private bool CanApply() => !IsApplying;

    [RelayCommand]
    private void SavePreset()
    {
        try
        {
            var operation = BuildOperation();
            if (operation is null) return;

            var presets = _presets.Load().ToList();
            var index = presets.FindIndex(preset => string.Equals(preset.Name, operation.Name, StringComparison.OrdinalIgnoreCase));
            if (index >= 0) presets[index] = operation;
            else presets.Add(operation);

            _presets.Save(presets);
            _logger.LogInformation("Пресет «{Name}» сохранён в {Path}", operation.Name, _presets.FilePath);
            SetStatus($"Пресет «{operation.Name}» сохранён.", StatusMessageType.Info);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to save preset.");
            SetStatus($"Не удалось сохранить пресет: {exception.Message}", StatusMessageType.Error);
        }
    }

    private TransferOperation? BuildOperation()
    {
        try
        {
            var name = string.IsNullOrWhiteSpace(PresetName) ? "Операция" : PresetName.Trim();
            var mode = SelectedMode.Value;

            var parameters = new List<TransferParameter>();
            foreach (var row in Parameters)
            {
                var source = NullIfEmpty(row.Source);
                if (source is null)
                {
                    SetStatus("Укажите переносимый параметр.", StatusMessageType.Error);
                    return null;
                }

                var target = mode == TransferMode.HostToNested ? source : NullIfEmpty(row.Target);
                if (target is null)
                {
                    SetStatus("Укажите параметр-приёмник.", StatusMessageType.Error);
                    return null;
                }

                parameters.Add(new TransferParameter(
                    new ParameterRef(source),
                    new ParameterRef(target),
                    row.IsSourceTypeParameter));
            }

            ElementScope scope;
            if (SelectedScope.Value == ScopeKind.ByFilter)
            {
                var categories = Categories
                    .Where(category => category.IsSelected)
                    .Select(category => category.BuiltInName)
                    .ToList();

                var rules = new List<ElementFilterRule>();
                foreach (var rule in FilterRules)
                {
                    var parameterName = NullIfEmpty(rule.ParameterName);
                    if (parameterName is null && string.IsNullOrWhiteSpace(rule.Value))
                        continue; // an unused blank rule row

                    if (parameterName is null)
                    {
                        SetStatus("Укажите параметр в правиле фильтра.", StatusMessageType.Error);
                        return null;
                    }

                    rules.Add(new ElementFilterRule(parameterName, rule.Operator, rule.Value));
                }

                if (categories.Count == 0 && rules.Count == 0)
                {
                    SetStatus("Задайте хотя бы одну категорию или правило фильтра.", StatusMessageType.Error);
                    return null;
                }

                scope = new ElementScope(ScopeKind.ByFilter, new ElementFilterDefinition(categories, rules));
            }
            else
            {
                scope = new ElementScope(SelectedScope.Value);
            }

            return new TransferOperation(name, mode, scope, parameters);
        }
        catch (ArgumentException exception)
        {
            SetStatus(exception.Message, StatusMessageType.Error);
            return null;
        }
    }

    private void RefreshCategories()
    {
        if (_uiApplication is null) return;
        var uiApplication = _uiApplication;

        _revit.Post(() =>
        {
            if (uiApplication.ActiveUIDocument is null) return;

            var categories = _engine.ListCategories();
            _dispatcher.InvokeIfNeeded(() =>
            {
                Categories.Clear();
                foreach (var category in categories) Categories.Add(new CategoryCheckItem(category));
            });
        });
    }

    private void RefreshParameters()
    {
        if (_uiApplication is null) return;
        var uiApplication = _uiApplication;

        _revit.Post(() =>
        {
            if (uiApplication.ActiveUIDocument is null) return;

            var document = uiApplication.ActiveUIDocument.Document;
            var names = _engine.ListParameterNames(document);
            var filterNames = _engine.ListFilterParameterNames(document);
            _dispatcher.InvokeIfNeeded(() =>
            {
                AvailableParameters.Clear();
                foreach (var name in names) AvailableParameters.Add(name);

                FilterParameters.Clear();
                foreach (var name in filterNames) FilterParameters.Add(name);
            });
        });
    }

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
