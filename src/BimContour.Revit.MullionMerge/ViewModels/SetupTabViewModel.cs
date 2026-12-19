using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.MullionMerge.Core.Definitions;
using BimContour.Revit.MullionMerge.Core.Results;
using BimContour.Revit.MullionMerge.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.MullionMerge.ViewModels;

/// <summary>Setup tab: choose the curtain-wall type and apply the merge rule.</summary>
public sealed partial class SetupTabViewModel : StatusViewModelBase
{
    private readonly MullionMergeService _service;
    private readonly ResultsTabViewModel _resultsTab;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<SetupTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    [ObservableProperty] private CurtainWallTypeOption? _selectedType;
    [ObservableProperty] private ProcessingScopeOption? _selectedProcessingScope;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _selectedTypeCountText = string.Empty;

    public ObservableCollection<CurtainWallTypeOption> Types { get; } = new();

    public IReadOnlyList<ProcessingScopeOption> ProcessingScopes { get; } =
    [
        new(
            MergeProcessingScope.All,
            "Все",
            "Обрабатывать все подходящие витражи: сверху, снизу и сложные."),
        new(
            MergeProcessingScope.TopOnly,
            "Только сверху",
            "Только линии целиком, где все удаляемые панели расположены сверху от остекления."),
        new(
            MergeProcessingScope.BottomOnly,
            "Только снизу",
            "Только линии целиком, где все удаляемые панели расположены снизу от остекления."),
        new(
            MergeProcessingScope.Complex,
            "Сложные",
            "Частичные цепочки слева и справа, а также витражи с несколькими направлениями.")
    ];

    public event Action? RunCompleted;

    public SetupTabViewModel(
        MullionMergeService service,
        ResultsTabViewModel resultsTab,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        JsonSettingsStore<AppSettings> store,
        ILogger<SetupTabViewModel> logger)
    {
        _service = service;
        _resultsTab = resultsTab;
        _revit = revit;
        _progress = progress;
        _store = store;
        _logger = logger;
    }

    public void Initialize(UIApplication uiApplication, AppSettings settings)
    {
        _uiApplication = uiApplication;
        SelectedProcessingScope = ProcessingScopes.FirstOrDefault(option => option.Scope == settings.ProcessingScope)
                                  ?? ProcessingScopes[0];
        var document = uiApplication.ActiveUIDocument?.Document;
        Types.Clear();
        if (document is null)
        {
            SelectedType = null;
            SelectedTypeCountText = "Витражи не найдены.";
            SetStatus("Откройте документ Revit.", StatusMessageType.Error);
            return;
        }

        try
        {
            foreach (var type in _service.ListCurtainWallTypes(document))
                Types.Add(new CurtainWallTypeOption(type));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "MullionMerge: не удалось получить список типов витражей.");
            SetStatus("Не удалось получить список типов: " + exception.Message, StatusMessageType.Error);
            SelectedType = null;
            SelectedTypeCountText = "Витражи не найдены.";
            return;
        }

        SelectedType = Types.FirstOrDefault(option =>
                           string.Equals(option.Name, settings.CurtainWallTypeName, StringComparison.OrdinalIgnoreCase))
                       ?? Types.OrderByDescending(option => option.Count)
                           .ThenBy(option => option.Name, StringComparer.CurrentCultureIgnoreCase)
                           .FirstOrDefault();

        if (SelectedType is null)
            SetStatus("В активном документе нет витражей.", StatusMessageType.Info);
        else
            SetStatus(string.Empty, StatusMessageType.Info);
        UpdateSelectedTypeCount();
        ApplyCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedTypeChanged(CurtainWallTypeOption? value)
    {
        UpdateSelectedTypeCount();
        ApplyCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value) => ApplyCommand.NotifyCanExecuteChanged();

    private void UpdateSelectedTypeCount()
    {
        SelectedTypeCountText = SelectedType is null
            ? "Витражи не найдены."
            : "Витражей этого типа в документе: " + SelectedType.Count;
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        var selected = SelectedType;
        var uiApplication = _uiApplication;
        if (selected is null)
        {
            SetStatus("Выберите тип витража.", StatusMessageType.Error);
            return;
        }
        if (uiApplication?.ActiveUIDocument is null)
        {
            SetStatus("Откройте документ Revit.", StatusMessageType.Error);
            return;
        }

        var scope = SelectedProcessingScope?.Scope ?? MergeProcessingScope.All;
        var settings = LoadSettings();
        MergeRule rule;
        try
        {
            rule = new MergeRule(
                settings.LowerPanelTypePatterns,
                settings.UpperPanelTypePatterns,
                settings.MullionTypePatterns,
                settings.AllowMultiBay,
                settings.GeometryToleranceMm);
        }
        catch (Exception exception)
        {
            SetStatus("Проверьте настройки правила: " + exception.Message, StatusMessageType.Error);
            return;
        }

        SaveSettings(settings, selected.Name, scope);
        IsBusy = true;
        SetStatus("Обработка витражей выбранного типа…", StatusMessageType.Info);
        _progress.Show("Импост в панель", uiApplication.MainWindowHandle);

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus("Документ закрыт — запуск отменён.", StatusMessageType.Error));
                    return;
                }

                var documentKey = DocumentIdentity.Key(document) ?? string.Empty;
                var result = _service.Apply(
                    document,
                    selected.TypeId,
                    selected.Name,
                    rule,
                    scope,
                    _progress.Report);
                var summary = MergeText.RunSummary(result);
                _dispatcher.InvokeIfNeeded(() =>
                {
                    _resultsTab.ShowRun(result, summary, documentKey);
                    SetStatus(summary, result.ErrorCount > 0 ? StatusMessageType.Error : StatusMessageType.Info);
                    RunCompleted?.Invoke();
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "MullionMerge: не удалось выполнить обработку.");
                _dispatcher.InvokeIfNeeded(() => SetStatus("Не удалось выполнить: " + exception.Message, StatusMessageType.Error));
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private bool CanApply() => !IsBusy && SelectedType is not null && _uiApplication?.ActiveUIDocument is not null;

    private AppSettings LoadSettings()
    {
        try
        {
            var settings = _store.Load() ?? new AppSettings();
            settings.EnsureCurrentVersion();
            return settings;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "MullionMerge: не удалось загрузить настройки — используются значения по умолчанию.");
            return new AppSettings();
        }
    }

    private void SaveSettings(AppSettings settings, string typeName, MergeProcessingScope scope)
    {
        try
        {
            settings.CurtainWallTypeName = typeName;
            settings.ProcessingScope = scope;
            _store.Save(settings);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "MullionMerge: не удалось сохранить настройки.");
        }
    }
}
