using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.CodeSchedules.Core.CheckViews;
using BimContour.Revit.CodeSchedules.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     Represents the «Виды проверки по значениям» tab: one row per paired-value variant of a
///     classifier code — the code with one value of its paired parameter list (e.g. code 12.03 with
///     «Demo_Тип помещения» = «Собственник (офис)») — its planned 3D view and the existence status,
///     with commands that create and open the views. The table is rebuilt from the «Спецификации
///     кодов» tab every time the tab is entered; the selection survives the rebuild.
/// </summary>
public sealed partial class CheckValueViewsTabViewModel : StatusViewModelBase
{
    private const string EmptyTableMessage =
        "Загрузите таблицу на вкладке «Спецификации кодов», чтобы увидеть виды проверки по значениям.";
    private const string EmptyVariantsMessage =
        "В таблице нет кодов с параметрами-списками значений — такие виды не нужны.";
    private const string NoDocumentMessage = "Откройте документ, чтобы увидеть виды проверки по значениям.";

    private readonly RevitTaskExecutor _revit;
    private readonly CheckViewService _service;
    private readonly PositionsTabViewModel _positionsTab;
    private readonly SettingsTabViewModel _settingsTab;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<CheckValueViewsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private bool _hasExistingSelection;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _emptyMessage = EmptyTableMessage;
    [ObservableProperty] private bool _isBusy;

    /// <summary>The planned value check views of the current table.</summary>
    public ObservableCollection<CheckValueViewRowViewModel> Rows { get; } = new();

    public CheckValueViewsTabViewModel(
        RevitTaskExecutor revit,
        CheckViewService service,
        PositionsTabViewModel positionsTab,
        SettingsTabViewModel settingsTab,
        ProgressWindowService progress,
        ILogger<CheckValueViewsTabViewModel> logger)
    {
        _revit = revit;
        _service = service;
        _positionsTab = positionsTab;
        _settingsTab = settingsTab;
        _progress = progress;
        _logger = logger;
    }

    /// <summary>
    ///     Keeps the UI application the commands run against; called on every window open.
    /// </summary>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    partial void OnIsBusyChanged(bool value)
    {
        CreateViewsCommand.NotifyCanExecuteChanged();
        OpenViewsCommand.NotifyCanExecuteChanged();
        OpenRowCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    ///     Rebuilds the table from the value check views of the loaded classifier table and refreshes the
    ///     existence status against the document. Called when the tab is selected; the row selection
    ///     survives.
    /// </summary>
    public void RefreshFromPositionsTab()
    {
        var plan = _positionsTab.ValueSpecs;
        var emptyMessage = _positionsTab.IsTableLoaded ? EmptyVariantsMessage : EmptyTableMessage;

        _revit.Post(() =>
        {
            try
            {
                var document = _uiApplication?.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        EmptyMessage = NoDocumentMessage;
                        ReplaceRows(Array.Empty<CheckViewSpec>(), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                        SetStatus(NoDocumentMessage, StatusMessageType.Error);
                    });
                    return;
                }

                var existingNames = _service.ListExistingViewNames(document);
                _dispatcher.InvokeIfNeeded(() =>
                {
                    EmptyMessage = emptyMessage;
                    ReplaceRows(plan, existingNames);
                    SetStatus(
                        _positionsTab.IsTableLoaded ? $"Видов проверки по значениям: {Rows.Count}." : string.Empty,
                        StatusMessageType.Info);
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "CodeSchedules: не удалось обновить виды проверки по значениям.");
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus($"Не удалось обновить виды проверки по значениям: {exception.Message}", StatusMessageType.Error));
            }
        });
    }

    /// <summary>
    ///     Selects or clears the selection flag on every row.
    /// </summary>
    public void SelectAll(bool select)
    {
        foreach (var row in Rows)
            row.IsSelected = select;
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void CreateViews()
    {
        var plan = Rows.Where(row => row.IsSelected).Select(row => row.Spec).ToList();
        if (plan.Count == 0)
        {
            SetStatus("Отметьте хотя бы один вид.", StatusMessageType.Error);
            return;
        }

        // The live «Настройки» tab values, not the saved file: an unsaved edit applies immediately.
        // The value check views filter every position category by this code parameter (a type
        // parameter works because each category gets its own filter); the multi-category instance
        // parameter of the schedule settings is not used here.
        var codeParameterName = _settingsTab.CodeParameterName.Trim();
        if (codeParameterName.Length == 0) codeParameterName = AppSettings.DefaultCodeParameterName;

        _logger.LogInformation(
            "CodeSchedules: запрошено создание проверочных видов по значениям — отмечено: {Count}.", plan.Count);
        IsBusy = true;
        _progress.Show("Создание проверочных видов по значениям", _uiApplication?.MainWindowHandle ?? IntPtr.Zero);
        _revit.Post(() =>
        {
            try
            {
                CreateViewsInRevit(plan, codeParameterName);
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void OpenViews()
    {
        var plan = Rows.Where(row => row.IsSelected && row.HasView).Select(row => row.Spec).ToList();
        if (plan.Count == 0)
        {
            SetStatus("Отметьте хотя бы один существующий вид.", StatusMessageType.Error);
            return;
        }

        _logger.LogInformation(
            "CodeSchedules: запрошено открытие проверочных видов по значениям — отмечено: {Count}.", plan.Count);
        IsBusy = true;
        _progress.Show("Открытие проверочных видов по значениям", _uiApplication?.MainWindowHandle ?? IntPtr.Zero);
        _revit.Post(() =>
        {
            try
            {
                OpenViewsInRevit(plan);
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    /// <summary>
    ///     Opens one row's view directly from the table. The row's «Есть» flag says the view existed
    ///     at the last refresh; the click asks the document again, so a view deleted since then is
    ///     reported instead of opened.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenRow))]
    private void OpenRow(CheckValueViewRowViewModel? row)
    {
        if (row is null || _uiApplication is null) return;

        var uiApplication = _uiApplication;
        var spec = row.Spec;
        _logger.LogInformation("CodeSchedules: запрошено открытие вида «{Name}».", spec.ViewName);
        _revit.Post(() => OpenRowInRevit(uiApplication, spec));
    }

    private bool CanOpenRow(CheckValueViewRowViewModel? row) => !IsBusy && row is { HasView: true };

    /// <summary>
    ///     Blocks both view commands while one of them is still queued or executing.
    /// </summary>
    private bool CanRun() => !IsBusy;
}
