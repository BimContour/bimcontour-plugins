using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     Represents the data and commands of the «Параметризация элементов этажом» tab: the element
///     scope, the excluded categories and the fill run. The target parameter and the level table are
///     read from the «Настройка» tab, so both tabs always run with the same state.
/// </summary>
public sealed partial class ParameterizeTabViewModel : StatusViewModelBase
{
    private static readonly LevelScopeOption[] ScopeOptions =
    [
        new("Все в проекте", LevelScope.AllInProject),
        new("Активный вид", LevelScope.ActiveView)
    ];

    private readonly RevitTaskExecutor _revit;
    private readonly LevelParameterEngine _engine;
    private readonly ResultsTabViewModel _results;
    private readonly SetupTabViewModel _setupTab;
    private readonly PlansTabViewModel _plansTab;
    private readonly ThreeDTabViewModel _threeDTab;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<ParameterizeTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    [ObservableProperty] private LevelScopeOption _selectedScope = ScopeOptions[0];
    [ObservableProperty] private bool _isApplying;

    public IReadOnlyList<LevelScopeOption> Scopes => ScopeOptions;

    public ObservableCollection<CategoryOptionViewModel> Categories { get; } = new();

    public ParameterizeTabViewModel(
        RevitTaskExecutor revit,
        LevelParameterEngine engine,
        ResultsTabViewModel results,
        SetupTabViewModel setupTab,
        PlansTabViewModel plansTab,
        ThreeDTabViewModel threeDTab,
        ProgressWindowService progress,
        ILogger<ParameterizeTabViewModel> logger)
    {
        _revit = revit;
        _engine = engine;
        _results = results;
        _setupTab = setupTab;
        _plansTab = plansTab;
        _threeDTab = threeDTab;
        _progress = progress;
        _logger = logger;
    }

    partial void OnIsApplyingChanged(bool value) => ApplyCommand.NotifyCanExecuteChanged();

    /// <summary>
    ///     Binds the tab to the active document. Runs synchronously inside the command's API context:
    ///     loads the stored scope and category exclusions, so the window opens already filled. The
    ///     parameter and the levels come from the «Настройка» tab.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;

        if (uiApplication.ActiveUIDocument is null)
        {
            _dispatcher.InvokeIfNeeded(() =>
            {
                // Do not leave the previous document's list behind.
                Categories.Clear();
                SelectedScope = ScopeOptions[0];
                SetStatus("Откройте документ, чтобы заполнить параметр этажа.", StatusMessageType.Error);
            });
            return;
        }

        try
        {
            var document = uiApplication.ActiveUIDocument.Document;
            var stored = new LevelSettingsStore(document).Load();
            var categories = _engine.ListCandidateCategories(document);
            var excludedIds = new HashSet<long>(stored?.ExcludedCategoryIds ?? Array.Empty<long>());
            var defaultExcludedIds = new HashSet<long>(_engine.ListDefaultExcludedCategoryIds(document));

            _dispatcher.InvokeIfNeeded(() =>
            {
                SelectedScope = ScopeOptions.FirstOrDefault(option => option.Value == (stored?.Scope ?? LevelScope.AllInProject))
                                ?? ScopeOptions[0];

                Categories.Clear();
                foreach (var category in categories)
                    Categories.Add(new CategoryOptionViewModel(
                        category.Id,
                        category.Name,
                        excludedIds.Contains(category.Id) || defaultExcludedIds.Contains(category.Id)));

                SetStatus(string.Empty, StatusMessageType.Info);
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to load parameterization settings.");
            _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось загрузить настройки: {exception.Message}", StatusMessageType.Error));
        }
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        var settings = BuildSettings();
        if (settings is null || _uiApplication is null) return;

        var uiApplication = _uiApplication;
        IsApplying = true;
        _progress.Show("Заполнение параметра этажа", uiApplication.MainWindowHandle);
        _revit.Post(() =>
        {
            try
            {
                if (uiApplication.ActiveUIDocument is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus("Откройте документ, чтобы заполнить параметр этажа.", StatusMessageType.Error));
                    return;
                }

                var document = uiApplication.ActiveUIDocument.Document;
                var summary = _engine.Apply(document, settings, _progress.Report);

                _dispatcher.InvokeIfNeeded(() =>
                {
                    SetStatus(FormatSummary(summary), HasProblems(summary) ? StatusMessageType.Error : StatusMessageType.Info);
                    _results.SetResults(summary.Elements, document);
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to apply level fill.");
                _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось применить: {exception.Message}", StatusMessageType.Error));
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

    private LevelParameterSettings? BuildSettings()
    {
        var parameterName = _setupTab.TargetParameterName.Trim();
        if (parameterName.Length == 0)
        {
            SetStatus("Укажите параметр этажа на вкладке «Настройка».", StatusMessageType.Error);
            return null;
        }

        var levels = _setupTab.Levels;
        if (levels.Count == 0 || levels.All(level => !level.IsIncluded))
        {
            SetStatus("Отметьте хотя бы один уровень на вкладке «Настройка».", StatusMessageType.Error);
            return null;
        }

        var withoutValue = levels.FirstOrDefault(level => level.IsIncluded && string.IsNullOrWhiteSpace(level.Value));
        if (withoutValue is not null)
        {
            SetStatus($"Укажите значение для уровня «{withoutValue.Name}» на вкладке «Настройка».", StatusMessageType.Error);
            return null;
        }

        var assignments = levels
            .Select(level => new LevelAssignment(level.Key, level.IsIncluded, level.Value))
            .ToList();

        var excludedCategoryIds = Categories
            .Where(category => category.IsExcluded)
            .Select(category => category.Id)
            .ToList();

        // The view tabs' template choice and the «Планы» checkbox are part of the same per-document
        // settings: carrying the in-memory selection over keeps it from being wiped by this save.
        return new LevelParameterSettings(
            parameterName,
            SelectedScope.Value,
            assignments,
            excludedCategoryIds,
            _plansTab.SelectedTemplateId,
            _threeDTab.SelectedTemplateId,
            _plansTab.ApplyFilter);
    }

    /// <summary>
    ///     Whether the summary reports something that needs the user's attention: failures and
    ///     skipped elements (missing parameter, read-only, undetermined level, not configured).
    ///     A fully clean run — everything applied or already correct — stays informational.
    /// </summary>
    private static bool HasProblems(ApplySummary summary) =>
        summary.FailedCount > 0
        || summary.MissingLevelCount > 0
        || summary.UndeterminedLevelCount > 0
        || summary.NotConfiguredCount > 0
        || summary.MissingParameterCount > 0
        || summary.ReadOnlyCount > 0;

    private static string FormatSummary(ApplySummary summary)
    {
        var parts = new List<string>
        {
            $"Записано: {summary.AppliedCount}",
            $"без изменений: {summary.UnchangedCount}",
            $"без параметра: {summary.MissingParameterCount}",
            $"только чтение: {summary.ReadOnlyCount}",
            $"ошибок: {summary.FailedCount}"
        };
        if (summary.ConvertedCount > 0)
            parts.Insert(1, $"преобразовано: {summary.ConvertedCount}");
        if (summary.MissingLevelCount > 0)
            parts.Add($"уровней не найдено: {summary.MissingLevelCount}");
        if (summary.MovedCount > 0)
            parts.Add($"по геометрии: {summary.MovedCount}");
        if (summary.FallbackBelowCount > 0)
            parts.Add($"по уровню ниже: {summary.FallbackBelowCount}");
        if (summary.UndeterminedLevelCount > 0)
            parts.Add($"не определён уровень: {summary.UndeterminedLevelCount}");
        if (summary.NotConfiguredCount > 0)
            parts.Add($"не настроено: {summary.NotConfiguredCount}");
        if (summary.ExcludedCount > 0)
            parts.Add($"исключено: {summary.ExcludedCount}");

        var message = string.Join(", ", parts) + ".";
        if (!summary.DocumentSaved)
            message += " Документ не сохранён — сохраните его вручную, иначе настройки потеряются при закрытии.";

        return message;
    }
}
