using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.CodeSchedules.Core.Categories;
using BimContour.Revit.CodeSchedules.Core.CheckViews;
using BimContour.Revit.CodeSchedules.Core.Classification;
using BimContour.Revit.CodeSchedules.Core.Schedules;
using BimContour.Revit.CodeSchedules.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     Represents the «Спецификации кодов» tab: the classifier table location, the per-code position rows
///     and the schedule creation run. The loaded table is also the source of the category schedules
///     of the «Спецификации категорий» tab and of the value check views of the «Виды проверки по
///     значениям» tab.
/// </summary>
public sealed partial class PositionsTabViewModel : StatusViewModelBase
{
    private readonly ClassifierTableReader _reader;
    private readonly ScheduleSpecBuilder _builder;
    private readonly CategoryScheduleSpecBuilder _categoryBuilder;
    private readonly ScheduleCreatorService _creator;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly JsonSettingsStore<AppSettings> _settingsStore;
    private readonly ILogger<PositionsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private IReadOnlyList<ScheduleSpec> _specs = Array.Empty<ScheduleSpec>();
    private IReadOnlyList<CategoryScheduleSpec> _categorySpecs = Array.Empty<CategoryScheduleSpec>();
    private IReadOnlyList<CheckViewSpec> _valueSpecs = Array.Empty<CheckViewSpec>();

    [ObservableProperty] private string _tableFilePath = string.Empty;
    [ObservableProperty] private bool _isTableLoaded;
    [ObservableProperty] private bool _isCreating;

    /// <summary>
    ///     The position rows of the loaded table.
    /// </summary>
    public ObservableCollection<PositionRowViewModel> Rows { get; } = new();

    /// <summary>
    ///     The schedule specs of the loaded table, one per unique code or code-less category. They
    ///     are the source of the «Виды проверки» tab.
    /// </summary>
    public IReadOnlyList<ScheduleSpec> Specs => _specs;

    /// <summary>
    ///     The category specs of the loaded table, one per unique Revit category. They are the source
    ///     of the «Спецификации категорий» tab.
    /// </summary>
    public IReadOnlyList<CategoryScheduleSpec> CategorySpecs => _categorySpecs;

    /// <summary>
    ///     The value check views of the loaded table, one per paired-value variant of a classifier
    ///     code. They are the source of the «Виды проверки по значениям» tab.
    /// </summary>
    public IReadOnlyList<CheckViewSpec> ValueSpecs => _valueSpecs;

    /// <summary>Whether the table has not been loaded yet, so the empty hint is shown.</summary>
    public bool IsEmpty => !IsTableLoaded;

    public PositionsTabViewModel(
        ClassifierTableReader reader,
        ScheduleSpecBuilder builder,
        CategoryScheduleSpecBuilder categoryBuilder,
        ScheduleCreatorService creator,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        JsonSettingsStore<AppSettings> settingsStore,
        ILogger<PositionsTabViewModel> logger)
    {
        _reader = reader;
        _builder = builder;
        _categoryBuilder = categoryBuilder;
        _creator = creator;
        _revit = revit;
        _progress = progress;
        _settingsStore = settingsStore;
        _logger = logger;

        Rows.CollectionChanged += OnRowsCollectionChanged;
    }

    /// <summary>Restores the last table path from the settings and reloads the table.</summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;

        var settings = _settingsStore.Load();
        if (TableFilePath.Length == 0 && !string.IsNullOrWhiteSpace(settings.TableFilePath))
            TableFilePath = settings.TableFilePath;

        if (File.Exists(TableFilePath)) LoadTable();
    }

    /// <summary>Selects or clears the selection on every row.</summary>
    public void SelectAll(bool select)
    {
        foreach (var row in Rows)
            row.IsSelected = select;
    }

    [RelayCommand]
    private void Browse()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите таблицу заполнения BIM-модели",
            Filter = "Таблицы Excel (*.xlsx)|*.xlsx|Все файлы (*.*)|*.*",
            CheckFileExists = true
        };

        if (!string.IsNullOrWhiteSpace(TableFilePath) && File.Exists(TableFilePath))
            dialog.FileName = TableFilePath;

        if (dialog.ShowDialog() != true) return;

        TableFilePath = dialog.FileName;
        LoadTable();
    }

    [RelayCommand(CanExecute = nameof(CanLoadTable))]
    private void LoadTable()
    {
        try
        {
            var table = _reader.Read(TableFilePath);
            _specs = _builder.Build(table);
            _categorySpecs = _categoryBuilder.Build(table);
            _valueSpecs = CheckValueViewSpecBuilder.Build(table);

            Rows.Clear();
            foreach (var spec in _specs)
                Rows.Add(new PositionRowViewModel(spec));

            IsTableLoaded = Rows.Count > 0;
            SaveTablePath();

            var status = $"Загружено {Rows.Count} позиций из листа «{table.SheetName}».";
            if (table.Warnings.Count > 0)
                status += " " + string.Join(" ", table.Warnings);
            SetStatus(status, table.Warnings.Count > 0 ? StatusMessageType.Error : StatusMessageType.Info);

            _logger.LogInformation("CodeSchedules: таблица «{Path}» загружена: {Count} позиций.",
                TableFilePath, Rows.Count);
        }
        catch (Exception exception)
        {
            _specs = Array.Empty<ScheduleSpec>();
            _categorySpecs = Array.Empty<CategoryScheduleSpec>();
            _valueSpecs = Array.Empty<CheckViewSpec>();
            Rows.Clear();
            IsTableLoaded = false;
            SetStatus($"Не удалось прочитать таблицу: {exception.Message}", StatusMessageType.Error);
            _logger.LogError(exception, "CodeSchedules: не удалось прочитать таблицу «{Path}».", TableFilePath);
        }
    }

    private bool CanLoadTable() => !IsCreating && !string.IsNullOrWhiteSpace(TableFilePath);

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private void Create()
    {
        if (_uiApplication is null) return;

        var selectedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Rows)
        {
            if (row.IsSelected) selectedNames.Add(row.Name);
        }

        var specs = _specs.Where(spec => selectedNames.Contains(spec.Name)).ToList();
        if (specs.Count == 0) return;

        var settings = _settingsStore.Load();
        var codeParameterName = string.IsNullOrWhiteSpace(settings.CodeParameterName)
            ? AppSettings.DefaultCodeParameterName
            : settings.CodeParameterName;
        var multiCategoryCodeParameterName = string.IsNullOrWhiteSpace(settings.MultiCategoryCodeParameterName)
            ? AppSettings.DefaultMultiCategoryCodeParameterName
            : settings.MultiCategoryCodeParameterName;

        var uiApplication = _uiApplication;
        IsCreating = true;
        _progress.Show("Создание спецификаций", uiApplication.MainWindowHandle);

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document
                    ?? throw new InvalidOperationException("Нет активного документа.");

                var result = _creator.Create(
                    document, specs, codeParameterName, multiCategoryCodeParameterName,
                    settings.SkipExistingSchedules, _progress.Report);

                _dispatcher.InvokeIfNeeded(() =>
                {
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
                    }

                    SetStatus(
                        $"Создано: {result.CreatedCount}, пропущено: {result.SkippedCount}, ошибок: {result.FailedCount}.",
                        result.FailedCount > 0 ? StatusMessageType.Error : StatusMessageType.Info);
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "CodeSchedules: не удалось создать спецификации.");
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus($"Не удалось создать спецификации: {exception.Message}", StatusMessageType.Error));
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsCreating = false);
            }
        });
    }

    private bool CanCreate()
        => !IsCreating && IsTableLoaded && Rows.Any(row => row.IsSelected);

    /// <summary>
    ///     Opens the row's schedule in Revit when it already exists in the document — created by
    ///     this run, an earlier one, or by hand. The document is asked on click, so the button
    ///     does not depend on the row's last creation status.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenSchedule))]
    private void OpenSchedule(PositionRowViewModel? row)
    {
        if (row is null || _uiApplication is null) return;

        var uiApplication = _uiApplication;
        var name = row.Name;
        _logger.LogInformation("CodeSchedules: запрошено открытие спецификации «{Name}».", name);
        _revit.Post(() => OpenScheduleInRevit(uiApplication, name));
    }

    private bool CanOpenSchedule(PositionRowViewModel? row) => !IsCreating && row is not null;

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
            _logger.LogError(exception, "CodeSchedules: не удалось открыть спецификацию «{Name}».", name);
            _dispatcher.InvokeIfNeeded(() =>
                SetStatus($"Не удалось открыть спецификацию: {exception.Message}", StatusMessageType.Error));
        }
    }

    private void OnRowsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        if (args.OldItems is not null)
        {
            foreach (PositionRowViewModel row in args.OldItems)
                row.PropertyChanged -= OnRowPropertyChanged;
        }

        if (args.NewItems is not null)
        {
            foreach (PositionRowViewModel row in args.NewItems)
                row.PropertyChanged += OnRowPropertyChanged;
        }

        CreateCommand.NotifyCanExecuteChanged();
        LoadTableCommand.NotifyCanExecuteChanged();
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(PositionRowViewModel.IsSelected))
            CreateCommand.NotifyCanExecuteChanged();
    }

    private void SaveTablePath()
    {
        var settings = _settingsStore.Load();
        settings.TableFilePath = TableFilePath;
        _settingsStore.Save(settings);
    }

    partial void OnIsCreatingChanged(bool value)
    {
        CreateCommand.NotifyCanExecuteChanged();
        LoadTableCommand.NotifyCanExecuteChanged();
        OpenScheduleCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsTableLoadedChanged(bool value)
    {
        CreateCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsEmpty));
    }
}
