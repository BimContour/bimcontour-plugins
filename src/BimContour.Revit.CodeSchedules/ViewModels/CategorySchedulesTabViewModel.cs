using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.CodeSchedules.Core.Categories;
using BimContour.Revit.CodeSchedules.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     Represents the «Спецификации категорий» tab: one row per unique Revit category of the loaded
///     classifier table with the parameter list the table marks for the category, the category schedule
///     creation run and the existence/open actions. The table is rebuilt from the «Спецификации
///     кодов» tab every time this tab is entered; the selection survives the rebuild.
/// </summary>
public sealed partial class CategorySchedulesTabViewModel : StatusViewModelBase
{
    private const string EmptyTableMessage =
        "Загрузите таблицу на вкладке «Спецификации кодов», чтобы увидеть категории.";
    private const string EmptyCategoriesMessage = "В таблице нет категорий Revit.";
    private const string NoDocumentMessage = "Откройте документ, чтобы создать спецификации категорий.";

    private readonly ScheduleCreatorService _creator;
    private readonly PositionsTabViewModel _positionsTab;
    private readonly SettingsTabViewModel _settingsTab;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<CategorySchedulesTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private IReadOnlyList<CategoryScheduleSpec>? _shownSpecs;

    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _emptyMessage = EmptyTableMessage;
    [ObservableProperty] private bool _isBusy;

    /// <summary>The category schedules of the loaded table.</summary>
    public ObservableCollection<CategoryScheduleRowViewModel> Rows { get; } = new();

    public CategorySchedulesTabViewModel(
        ScheduleCreatorService creator,
        PositionsTabViewModel positionsTab,
        SettingsTabViewModel settingsTab,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        ILogger<CategorySchedulesTabViewModel> logger)
    {
        _creator = creator;
        _positionsTab = positionsTab;
        _settingsTab = settingsTab;
        _revit = revit;
        _progress = progress;
        _logger = logger;
    }

    /// <summary>
    ///     Keeps the UI application the commands run against; called on every window open.
    /// </summary>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    /// <summary>
    ///     Selects or clears the selection flag on every row.
    /// </summary>
    public void SelectAll(bool select)
    {
        foreach (var row in Rows)
            row.IsSelected = select;
    }

    /// <summary>
    ///     Rebuilds the table from the categories of the loaded classifier table. Called when the tab is
    ///     selected; a table that has not been reloaded since the last rebuild keeps its rows, so the
    ///     statuses of the last creation run survive a tab switch. The row selection survives a
    ///     rebuild.
    /// </summary>
    public void RefreshFromPositionsTab()
    {
        var specs = _positionsTab.CategorySpecs;
        if (ReferenceEquals(specs, _shownSpecs)) return;

        EmptyMessage = _positionsTab.IsTableLoaded ? EmptyCategoriesMessage : EmptyTableMessage;
        ReplaceRows(specs);

        SetStatus(
            _positionsTab.IsTableLoaded ? $"Категорий в таблице: {Rows.Count}." : string.Empty,
            StatusMessageType.Info);
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void CreateSchedules()
    {
        var plan = Rows.Where(row => row.IsSelected).Select(row => row.Spec).ToList();
        if (plan.Count == 0) return;

        // The live «Настройки» tab values, not the saved file: an unsaved edit applies immediately.
        var codeParameterName = _settingsTab.CodeParameterName.Trim();
        if (codeParameterName.Length == 0) codeParameterName = AppSettings.DefaultCodeParameterName;

        var skipExisting = _settingsTab.SkipExistingSchedules;
        _logger.LogInformation(
            "CodeSchedules: запрошено создание спецификаций категорий — отмечено: {Count}.", plan.Count);

        IsBusy = true;
        _progress.Show("Создание спецификаций категорий", _uiApplication?.MainWindowHandle ?? IntPtr.Zero);
        _revit.Post(() =>
        {
            try
            {
                CreateSchedulesInRevit(plan, codeParameterName, skipExisting);
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    /// <summary>
    ///     Opens the row's category schedule in Revit when it already exists in the document —
    ///     created by this run, an earlier one, or by hand. The document is asked on click, so the
    ///     button does not depend on the row's last creation status.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenRow))]
    private void OpenRow(CategoryScheduleRowViewModel? row)
    {
        if (row is null || _uiApplication is null) return;

        var uiApplication = _uiApplication;
        var name = row.OpenName;
        _logger.LogInformation("CodeSchedules: запрошено открытие спецификации категории «{Name}».", name);
        _revit.Post(() => OpenScheduleInRevit(uiApplication, name));
    }

    private bool CanRun() => !IsBusy && HasSelection;

    private bool CanOpenRow(CategoryScheduleRowViewModel? row) => !IsBusy && row is not null;

    partial void OnIsBusyChanged(bool value)
    {
        CreateSchedulesCommand.NotifyCanExecuteChanged();
        OpenRowCommand.NotifyCanExecuteChanged();
    }

    private void CreateSchedulesInRevit(
        IReadOnlyList<CategoryScheduleSpec> plan, string codeParameterName, bool skipExisting)
    {
        try
        {
            var document = _uiApplication?.ActiveUIDocument?.Document;
            if (document is null)
            {
                _dispatcher.InvokeIfNeeded(() => SetStatus(NoDocumentMessage, StatusMessageType.Error));
                return;
            }

            var result = _creator.CreateForCategories(
                document, plan, codeParameterName, skipExisting, _progress.Report);

            _dispatcher.InvokeIfNeeded(() =>
            {
                // The category names of the batch are unique (the Core builder suffixes colliding
                // sanitized names), so a plain name index maps every outcome to its row.
                var rowsByName = Rows.ToDictionary(row => row.Name, StringComparer.OrdinalIgnoreCase);
                foreach (var outcome in result.Outcomes)
                {
                    if (!rowsByName.TryGetValue(outcome.Name, out var row)) continue;

                    row.Status = outcome.Status switch
                    {
                        ScheduleOutcomeStatus.Created => "Создана",
                        ScheduleOutcomeStatus.Skipped => "Пропущена",
                        _ => "Ошибка"
                    };
                    row.StatusDetail = outcome.Message;

                    // Remember the copy's actual name so «Открыть» finds a suffixed schedule; a
                    // skipped or failed row keeps looking the requested name up.
                    if (outcome.CreatedName is not null) row.CreatedName = outcome.CreatedName;
                }

                SetStatus(
                    $"Создано: {result.CreatedCount}, пропущено: {result.SkippedCount}, ошибок: {result.FailedCount}.",
                    result.FailedCount > 0 ? StatusMessageType.Error : StatusMessageType.Info);
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "CodeSchedules: не удалось создать спецификации категорий.");
            _dispatcher.InvokeIfNeeded(() =>
                SetStatus($"Не удалось создать спецификации категорий: {exception.Message}", StatusMessageType.Error));
        }
    }

    private void OpenScheduleInRevit(UIApplication uiApplication, string name)
    {
        try
        {
            var uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument is null)
            {
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus("Откройте документ, чтобы открыть спецификацию.", StatusMessageType.Error));
                return;
            }

            var outcome = _creator.OpenSchedule(uiDocument, name);
            _dispatcher.InvokeIfNeeded(() =>
            {
                switch (outcome.Status)
                {
                    case ScheduleOpenOutcomeStatus.Opened:
                        SetStatus($"Открыта спецификация «{outcome.Name}».", StatusMessageType.Info);
                        break;
                    case ScheduleOpenOutcomeStatus.Missing:
                        SetStatus($"Спецификация «{outcome.Name}» не найдена в документе.", StatusMessageType.Error);
                        break;
                    default:
                        SetStatus($"Не удалось открыть спецификацию: {outcome.Message}", StatusMessageType.Error);
                        break;
                }
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "CodeSchedules: не удалось открыть спецификацию категории «{Name}».", name);
            _dispatcher.InvokeIfNeeded(() =>
                SetStatus($"Не удалось открыть спецификацию: {exception.Message}", StatusMessageType.Error));
        }
    }

    /// <summary>
    ///     Replaces the table's rows. A category the table already had keeps its selection; a category
    ///     that appeared after the table was reloaded starts selected.
    /// </summary>
    private void ReplaceRows(IReadOnlyList<CategoryScheduleSpec> specs)
    {
        var knownNames = new HashSet<string>(
            Rows.Select(row => row.Name), StringComparer.OrdinalIgnoreCase);
        var selectedNames = new HashSet<string>(
            Rows.Where(row => row.IsSelected).Select(row => row.Name), StringComparer.OrdinalIgnoreCase);

        Rows.Clear();
        foreach (var spec in specs)
        {
            var isSelected = !knownNames.Contains(spec.Name) || selectedNames.Contains(spec.Name);
            var row = new CategoryScheduleRowViewModel(spec, isSelected);
            row.PropertyChanged += OnRowPropertyChanged;
            Rows.Add(row);
        }

        UpdateSelectionState();
        IsEmpty = Rows.Count == 0;
        _shownSpecs = specs;
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(CategoryScheduleRowViewModel.IsSelected)) UpdateSelectionState();
    }

    private void UpdateSelectionState()
    {
        HasSelection = Rows.Any(row => row.IsSelected);
        CreateSchedulesCommand.NotifyCanExecuteChanged();
        OpenRowCommand.NotifyCanExecuteChanged();
    }
}
