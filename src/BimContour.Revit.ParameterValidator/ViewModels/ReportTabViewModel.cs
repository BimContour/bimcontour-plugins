using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Data;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.ParameterValidator.Core.Models;
using BimContour.Revit.ParameterValidator.Core.Validation;
using BimContour.Revit.ParameterValidator.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Tables;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ParameterValidator.ViewModels;

/// <summary>
///     Represents the «Отчёт» tab: the diagrams and the element table of one validation run, the
///     run itself and the selection of the table rows in Revit. The diagrams and the chart filter
///     live in <c>ReportTabViewModel.Charts.cs</c>.
/// </summary>
public sealed partial class ReportTabViewModel : ResultsTableViewModel<ResultRowViewModel>
{
    private const string NoRunMessage = "Анализ не запускался.";
    private const string NoElementsMessage = "Анализ не обработал ни одного элемента.";
    private const string NoMatchesMessage = "Ничего не найдено по заданным фильтрам.";
    private const string OtherDocumentMessage =
        "Результаты относятся к другому документу — переключитесь на него или запустите анализ заново.";

    /// <summary>
    ///     The largest table that can be grouped. The validator groups by category only, so a large
    ///     row count yields two dozen groups at most and the grid virtualizes their containers:
    ///     regrouping and filtering 200 000 rows through <see cref="ListCollectionView" /> takes a
    ///     few hundred milliseconds (measured on WPF collection views). The AssignerClass tables keep
    ///     their 50 000 limit — they group by arbitrary columns and rebuild the groups on every row
    ///     change, which is the memory pressure that took Revit down natively.
    /// </summary>
    private const int MaxGroupingRows = 200_000;

    private readonly ValidationService _validationService;
    private readonly CodeScheduleService _codeSchedules;
    private readonly SettingsTabViewModel _settingsTab;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<ReportTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly BulkObservableCollection<ResultRowViewModel> _visibleRowsSource = new();

    private UIApplication? _uiApplication;
    private ValidationSummary? _summary;
    private string? _runDocumentKey;
    private bool _hasRun;
    private bool _tableFilterAttached;
    private IReadOnlyList<ResultRowViewModel> _openScheduleRows = Array.Empty<ResultRowViewModel>();

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _summaryText = NoRunMessage;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isStatusError;
    [ObservableProperty] private bool _hasWarnings;

    public ReportTabViewModel(
        ValidationService validationService,
        CodeScheduleService codeSchedules,
        SettingsTabViewModel settingsTab,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        ILogger<ReportTabViewModel> logger)
        : base(revit, NoRunMessage, OtherDocumentMessage)
    {
        _validationService = validationService;
        _codeSchedules = codeSchedules;
        _settingsTab = settingsTab;
        _revit = revit;
        _progress = progress;
        _logger = logger;

        // The table is bound to this view: the chart filter narrows the source collection, so the
        // header filters of the shared controller and the chart filter can coexist. Both filters
        // live in different layers — the chart filter removes rows from the source, the column
        // filter is applied by the controller to this view's default view.
        VisibleRows = CollectionViewSource.GetDefaultView(_visibleRowsSource);
    }

    /// <summary>The rows visible through the chart filter, bound to the table.</summary>
    public ICollectionView VisibleRows { get; }

    /// <summary>The non-blocking warnings of the last run (table reading and unresolved categories).</summary>
    public ObservableCollection<string> Warnings { get; } = new();

    /// <summary>The colored status legend next to «Анализировать»; rebuilt after every run.</summary>
    public ObservableCollection<StatusLegendItem> StatusLegend { get; } = new();

    /// <summary>Keeps the UI application the run and the selection command work against.</summary>
    public new void Attach(UIApplication uiApplication)
    {
        base.Attach(uiApplication);
        _uiApplication = uiApplication;
    }

    /// <summary>
    ///     Wires the table's header filters; a filter change only refreshes the empty state, because
    ///     the controller owns the view's filter. Must be called after
    ///     <see cref="ResultsTableViewModel{TRow}.AttachTableFilter" />, so this handler sees the
    ///     controller's filter already applied.
    /// </summary>
    public void AttachChartFilter(TableFilterController controller)
    {
        if (_tableFilterAttached) return;

        _tableFilterAttached = true;
        controller.Changed += (_, _) => _dispatcher.InvokeIfNeeded(UpdateEmptyState);
    }

    partial void OnIsBusyChanged(bool value) => RunAnalysisCommand.NotifyCanExecuteChanged();

    /// <summary>
    ///     Validates the tab's state, reads the table and runs the analysis on the Revit thread under
    ///     the progress window. The document and the settings are captured before the post: the
    ///     analysis must not read the active document again when the user has switched.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void RunAnalysis()
    {
        var uiApplication = _uiApplication;
        var document = uiApplication?.ActiveUIDocument?.Document;
        if (uiApplication is null || document is null)
        {
            ShowError("Откройте документ, чтобы запустить анализ.");
            return;
        }

        var settings = _settingsTab.BuildSettings();
        if (settings is null)
        {
            ShowError("Укажите таблицу и имя параметра кода на вкладке «Настройка».");
            return;
        }

        if (!File.Exists(settings.TableFilePath))
        {
            ShowError($"Файл таблицы не найден: {settings.TableFilePath}");
            return;
        }

        // The settings tab keeps the state of the document the window was opened on. After a
        // document switch its settings must not leak into the analysis of another document.
        var documentKey = DocumentKey(document);
        if (_settingsTab.DocumentKey is { } settingsDocumentKey
            && !string.Equals(settingsDocumentKey, documentKey, StringComparison.Ordinal))
        {
            ShowError("Настройки относятся к другому документу — переоткройте окно плагина на нужном документе.");
            return;
        }

        if (!RunGuard.TryBegin())
        {
            SetStatus("Дождитесь завершения текущей операции.", isError: true);
            return;
        }

        _runDocumentKey = documentKey;
        IsBusy = true;
        SetStatus("Анализ выполняется…", isError: false);
        _progress.Show("Проверка параметров", uiApplication.MainWindowHandle);
        _revit.Post(() => RunOnRevitThread(document, settings));
    }

    private bool CanRun() => !IsBusy;

    private void RunOnRevitThread(Document document, ValidationSettings settings)
    {
        string? error = null;
        try
        {
            var result = _validationService.Analyze(document, settings, new ProgressReporter(_progress));
            _dispatcher.InvokeIfNeeded(() => ApplyResult(result));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ParameterValidator: не удалось выполнить анализ.");
            error = $"Не удалось выполнить анализ: {exception.Message}";
        }
        finally
        {
            // The modal notification can only be shown after the progress window is closed.
            _progress.Close();
        }

        if (error is not null) ShowError(error);

        RunGuard.End();
        _dispatcher.InvokeIfNeeded(() => IsBusy = false);
    }

    /// <summary>Replaces the table, the diagrams and the summary line with a new run's outcome.</summary>
    private void ApplyResult(ValidationRunResult result)
    {
        _hasRun = true;
        _summary = result.Summary;

        ShowRows(result.Records.Select(record => new ResultRowViewModel(record)), _runDocumentKey);

        Warnings.Clear();
        foreach (var warning in result.Warnings) Warnings.Add(warning);
        HasWarnings = Warnings.Count > 0;

        SummaryText = FormatSummary(result);

        StatusLegend.Clear();
        foreach (var status in StatusOrder)
        {
            if (result.Summary.StatusCounts.TryGetValue(status, out var count) && count > 0)
                StatusLegend.Add(new StatusLegendItem(status, count));
        }

        var summary = result.Warnings.Count == 0
            ? "Анализ завершён."
            : $"Анализ завершён, предупреждений: {result.Warnings.Count}.";
        SetStatus(summary, isError: false);

        // A fresh run starts unfiltered: a sector the previous filter pointed to may no longer
        // exist, and an invisible filter would leave the table empty with no sector to click.
        ResetChartFilterState();
        RebuildCharts();

        // The chart filter indexes are built for the rows of this run, after the category pie
        // refreshed the «top categories» set the «Остальные» aggregate is computed against.
        BuildChartFilterIndex();
        RebuildCategoryFilterOptions();

        RebuildVisibleRows();
        UpdateGrouping();
        UpdateEmptyState();
    }

    /// <summary>
    ///     Clears the run and the diagrams when the active document changes; the header filters are
    ///     cleared by the base class through the attached controller.
    /// </summary>
    protected override void OnReset()
    {
        _hasRun = false;
        _summary = null;
        _runDocumentKey = null;

        _visibleRowsSource.ReplaceAll(Array.Empty<ResultRowViewModel>());
        Warnings.Clear();
        HasWarnings = false;
        StatusLegend.Clear();
        SummaryText = NoRunMessage;
        ClearChartFilters();
        CategoryFilterOptions.Clear();
        SetStatus(string.Empty, isError: false);
    }

    /// <summary>
    ///     Refreshes the empty state from the table view, which already carries both the chart filter
    ///     (through the source collection) and the column filters (through the controller).
    /// </summary>
    private void UpdateEmptyState()
    {
        IsEmpty = VisibleRows.IsEmpty;
        EmptyMessage = !_hasRun
            ? NoRunMessage
            : AllRows.Count == 0
                ? NoElementsMessage
                : NoMatchesMessage;
    }

    /// <summary>Groups the table by category, unless the table is too large for a grouped view.</summary>
    private void UpdateGrouping()
    {
        if (VisibleRows is not ListCollectionView view) return;

        view.GroupDescriptions.Clear();
        var count = _visibleRowsSource.Count;
        if (count == 0) return;

        if (count > MaxGroupingRows)
        {
            SetStatus(
                $"Группировка недоступна: в таблице {count:N0} элементов (лимит {MaxGroupingRows:N0}).",
                isError: true);
            return;
        }

        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ResultRowViewModel.CategoryDisplay)));
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        IsStatusError = isError;
    }

    private void ShowError(string message)
    {
        SetStatus(message, isError: true);
        _dispatcher.InvokeIfNeeded(() => Notifications.ShowError(message));
    }

    /// <summary>
    ///     One row per validated element, so the ids are selected as they are. Ids that are not
    ///     positive are dropped: Revit 2022/2023 expose 64-bit ids as negative int values, and such
    ///     an id cannot be resolved (see the AGENTS.md gotcha).
    /// </summary>
    protected override ICollection<ElementId> GetExistingElementIds(
        Document document,
        IReadOnlyList<ResultRowViewModel> rows) =>
        rows.Select(row => row.ElementId)
            .Where(id => id > 0)
            .Select(id => id.ToElementId())
            .Where(id => id.ToElement(document) is not null)
            .ToList();

    protected override void LogSelectionError(Exception exception) =>
        _logger.LogError(exception, "ParameterValidator: не удалось выделить элементы в модели.");

    /// <summary>Remembers the rows for the row-scoped «Открыть спецификацию» action.</summary>
    public override void SetSelectedRows(IReadOnlyList<ResultRowViewModel> rows)
    {
        base.SetSelectedRows(rows);
        _openScheduleRows = rows;
    }

    /// <summary>
    ///     Opens the schedule of the selected rows' code, creating it on demand: a single-category
    ///     schedule named «&lt;Код&gt; &lt;Описание&gt;» (the CodeSchedules naming), with the family,
    ///     type and count fields and the code filter. The rows must share one code; the schedule
    ///     creation is refused when their elements span several categories.
    /// </summary>
    [RelayCommand]
    private void OpenSchedule()
    {
        if (_openScheduleRows.Count == 0 || _uiApplication is null) return;

        var uiApplication = _uiApplication;

        // Captured on the UI thread: the selection and the document may change before the Revit thread runs.
        var uiDocument = uiApplication.ActiveUIDocument;
        if (uiDocument is null)
        {
            SelectionMessage = "Откройте документ, чтобы открыть спецификацию.";
            return;
        }

        var document = uiDocument.Document;
        if (_runDocumentKey is null || !string.Equals(_runDocumentKey, DocumentKey(document), StringComparison.Ordinal))
        {
            SelectionMessage = OtherDocumentMessage;
            return;
        }

        var codes = _openScheduleRows
            .Select(row => row.Code)
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (codes.Count != 1)
        {
            SelectionMessage = codes.Count == 0
                ? "У выбранных элементов нет кода классификатора."
                : "Выберите элементы с одним кодом классификатора.";
            return;
        }

        var settings = _settingsTab.BuildSettings();
        if (settings is null)
        {
            SelectionMessage = "Укажите таблицу на вкладке «Настройка», чтобы найти описание кода.";
            return;
        }

        var code = codes[0]!;
        var tablePath = settings.TableFilePath;
        var codeParameterName = settings.CodeParameterName;
        var elementIds = _openScheduleRows
            .Select(row => row.ElementId)
            .Where(id => id > 0)
            .Select(id => id.ToElementId())
            .ToList();

        _revit.Post(() =>
        {
            try
            {
                var message = _codeSchedules.OpenForCode(uiDocument, tablePath, codeParameterName, code, elementIds);
                _dispatcher.InvokeIfNeeded(() => SelectionMessage = message);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "ParameterValidator: не удалось открыть спецификацию кода «{Code}».", code);
                _dispatcher.InvokeIfNeeded(() => SelectionMessage = $"Не удалось открыть спецификацию: {exception.Message}");
            }
        });
    }
}
