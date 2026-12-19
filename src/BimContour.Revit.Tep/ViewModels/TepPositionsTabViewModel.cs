using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Settings;
using BimContour.Revit.Tep.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Tables;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Tep.ViewModels;

/// <summary>
///     Represents the «Расчёт» tab: the calculate and copy commands, the summary of the last run, the
///     warnings, the table of the catalog positions, the calculation trace of the selected position
///     and the demonstration of a computed floor contour in the model. The Revit work runs on the
///     Revit thread through the handlers the manager attaches.
/// </summary>
public sealed partial class TepPositionsTabViewModel : StatusViewModelBase
{
    private const string NoRunMessage =
        "Нажмите «Рассчитать», чтобы получить показатели по активному документу и загруженным связям.";

    private const string NoResultMessage = "Расчёт не вернул ни одной позиции.";
    private const string NoMatchesMessage = "Ничего не найдено по заданным фильтрам.";

    private readonly TepSettingsTabViewModel _settingsTab;
    private readonly TepMethodRegistry _methodRegistry = TepMethodRegistry.CreateDefault();
    private readonly ILogger<TepPositionsTabViewModel> _logger;

    private TepReport? _report;
    private TableFilterController? _tableFilter;
    private bool _hasRun;
    private bool _suppressCorpusSelect;

    /// <summary>
    ///     Метод расчёта изменили, пока шла операция: пересчёт нужно повторить после её завершения —
    ///     иначе отчёт остался бы посчитанным по прежнему выбору.
    /// </summary>
    private bool _methodApplyPending;

    /// <summary>
    ///     Отображаемое имя корпуса (имя + число элементов) → имя корпуса в снимке. ComboBox списка
    ///     корпусов показывает число элементов: почти пустые группы из связей (пара элементов) сразу
    ///     видны, а выбор по умолчанию — самый представительный именованный корпус.
    /// </summary>
    private readonly Dictionary<string, string> _corpusNameByDisplay = new(StringComparer.Ordinal);

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _summaryText = string.Empty;
    [ObservableProperty] private string _emptyMessage = NoRunMessage;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private bool _hasWarnings;
    [ObservableProperty] private TepPositionRowViewModel? _selectedPosition;
    [ObservableProperty] private string? _selectedCorpus;
    [ObservableProperty] private bool _hasCorpora;
    [ObservableProperty] private string _traceHeader = "Проверочный след";
    [ObservableProperty] private string _traceNote = string.Empty;
    [ObservableProperty] private string _traceText = TepTraceText.Hint;

    /// <summary>Creates the tab view model.</summary>
    /// <param name="settingsTab">The «Настройки» tab that supplies the calculation settings.</param>
    /// <param name="logger">The plugin log.</param>
    public TepPositionsTabViewModel(TepSettingsTabViewModel settingsTab, ILogger<TepPositionsTabViewModel> logger)
    {
        _settingsTab = settingsTab;
        _logger = logger;
        Rows = CollectionViewSource.GetDefaultView(AllRows);
        SetStatus(NoRunMessage, StatusMessageType.Info);
    }

    /// <summary>
    ///     Raised on the UI thread after a successful run with its result: the main view model feeds
    ///     the «Источники» and «Настройки» tabs from it.
    /// </summary>
    public event Action<TepCalculationResult>? RunCompleted;

    /// <summary>
    ///     Операция проверки в модели (построить/удалить/показать) завершена: название операции и
    ///     результат с сообщениями сервисов и подсчётом элементов. Вкладка «Результаты» показывает
    ///     сообщения и таблицу элементов, поэтому строка состояния остаётся короткой фразой.
    /// </summary>
    public event Action<string, TepContourDemoResult>? CheckElementsOperationCompleted;

    /// <summary>
    ///     The calculation entry point provided by the manager: it reads the model and calculates on
    ///     the Revit thread. <see langword="null" /> when the window is used without its manager.
    /// </summary>
    public Func<TepSettings, string?, Task<TepCalculationResult?>>? CalculateHandler { get; set; }

    /// <summary>
    ///     The corpus switch entry point provided by the manager: it recalculates the report from the
    ///     snapshot of the last run (no model re-read). <see langword="null" /> when the window is used
    ///     without its manager.
    /// </summary>
    public Func<string, Task<TepCalculationResult?>>? SelectCorpusHandler { get; set; }

    /// <summary>
    ///     Пересчёт отчёта по выбранному в «Позициях» методу расчёта: выполняется по снимку последнего
    ///     прогона, модель повторно не читается. <see langword="null" /> — окно без менеджера.
    /// </summary>
    public Func<TepSettings, Task<TepCalculationResult?>>? RecalculateHandler { get; set; }

    /// <summary>
    ///     Creates the temporary check floors by the computed contour of a position and selects them
    ///     in the model; provided by the manager, because the Revit work runs on the Revit thread.
    ///     <see langword="null" /> when the window is used without its manager.
    /// </summary>
    public Func<string, Task<TepContourDemoResult?>>? ShowContourHandler { get; set; }

    /// <summary>
    ///     Removes the check floors the plugin created in the active document; provided by the
    ///     manager, because the Revit work runs on the Revit thread. <see langword="null" /> when the
    ///     window is used without its manager.
    /// </summary>
    public Func<Task<TepContourDemoResult?>>? RemoveContoursHandler { get; set; }

    /// <summary>
    ///     Построение сразу всех проверочных элементов расчёта (стен периметра НЧ/ПЧ, объёмов этажей и
    ///     перекрытий по контурам) в активном документе; предоставляется менеджером, работа идёт на
    ///     Revit-потоке. <see langword="null" /> — окно без менеджера.
    /// </summary>
    public Func<Task<TepContourDemoResult?>>? BuildAllElementsHandler { get; set; }

    /// <summary>Every row of the last run, before filtering.</summary>
    public BulkObservableCollection<TepPositionRowViewModel> AllRows { get; } = new();

    /// <summary>The filtered view bound to the table; the header filters act on it.</summary>
    public ICollectionView Rows { get; }

    /// <summary>The warnings of the model snapshot the last run was calculated from.</summary>
    public BulkObservableCollection<string> Warnings { get; } = new();

    /// <summary>
    ///     The corpora found in the model: every corpus has its own ТЭП. The window shows the calculated
    ///     report of <see cref="SelectedCorpus" />; switching it recalculates from the same snapshot.
    ///     Items are display strings with the element count (see <see cref="BuildCorpusDisplay" />), so a
    ///     nearly empty corpus from a link is visible right away and is not the default selection.
    /// </summary>
    public ObservableCollection<string> Corpora { get; } = new();

    /// <summary>The document that produced the current rows; null before the first run.</summary>
    public string? SourceDocumentKey { get; private set; }

    /// <summary>Whether the run summary is available for the toolbar hint.</summary>
    public bool HasSummary => !string.IsNullOrWhiteSpace(SummaryText);

    /// <summary>
    ///     The snapshot warnings for the hint: the header and one line per warning. The run summary and
    ///     the warnings are kept out of the window as gray paragraphs: they open in the «i» tooltips.
    /// </summary>
    public string WarningsText => Warnings.Count == 0
        ? string.Empty
        : "Предупреждения сборки модели:" + Environment.NewLine + "• "
          + string.Join(Environment.NewLine + "• ", Warnings);

    /// <summary>
    ///     The trace hint: the purpose of the verification trace plus the method's note (when the
    ///     selected position has one), so the note does not take a gray line under the header.
    /// </summary>
    public string TraceHint => string.IsNullOrWhiteSpace(TraceNote)
        ? TraceHintText
        : TraceHintText + Environment.NewLine + Environment.NewLine + TraceNote;

    private const string TraceHintText =
        "Проверочный след показывает, откуда взято значение: этажи и их отметки, документы, количество "
        + "элементов и применённую формулу. Текст можно выделить и скопировать.";

    /// <summary>
    ///     Whether the selected position has a computed floor contour, so the «Показать контур в
    ///     модели» action applies; the view hides the action for other positions.
    /// </summary>
    public bool CanShowContour => SelectedPosition?.HasDemonstrableContour == true;

    /// <summary>
    ///     Whether the corpus switcher is usable: there is more than one corpus and no run is in flight.
    ///     The switch recalculates the report from the snapshot of the last run.
    /// </summary>
    public bool CanSwitchCorpus => HasCorpora && !IsBusy;

    /// <summary>
    ///     Wires the table's header filters: every filter change refreshes the empty state. Idempotent:
    ///     the window may re-attach after a document switch.
    /// </summary>
    /// <param name="controller">The grid's filter controller.</param>
    public void AttachTableFilter(TableFilterController controller)
    {
        if (controller is null) throw new ArgumentNullException(nameof(controller));
        if (_tableFilter is not null) return;

        _tableFilter = controller;
        _tableFilter.Changed += (_, _) => UpdateEmptyState();
    }

    /// <summary>
    ///     Replaces the table with the results of <paramref name="result" />: one row per catalog
    ///     position, the snapshot warnings and the summary line. Details of the selected row are
    ///     reset, because the previous trace belongs to another run.
    /// </summary>
    /// <param name="result">The result of the calculation runner.</param>
    public void ShowResult(TepCalculationResult result)
    {
        if (result is null) throw new ArgumentNullException(nameof(result));

        var report = result.Report;
        _report = report;
        _hasRun = true;

        // Keep the reviewed position selected when only the corpus changed: the trace then belongs to
        // the same position of the new corpus.
        string? selectedPositionId = SelectedPosition?.Position.Id;

        // Корпус больше не влияет на расчёт: показатели считаются по всей модели, поэтому список
        // корпусов и переключатель в окне скрыты.
        _suppressCorpusSelect = true;
        try
        {
            _corpusNameByDisplay.Clear();
            Corpora.Clear();
            HasCorpora = false;
            SelectedCorpus = null;
        }
        finally
        {
            _suppressCorpusSelect = false;
        }

        var rows = report.Positions.Select(position => new TepPositionRowViewModel(position, _methodRegistry)).ToList();
        AllRows.ReplaceAll(rows);
        Warnings.ReplaceAll(result.Warnings);
        HasWarnings = result.Warnings.Count > 0;
        OnPropertyChanged(nameof(WarningsText));

        SourceDocumentKey = report.Documents.Count > 0 ? report.Documents[0].Key : null;
        SummaryText = BuildSummary(report, result.Duration);
        SelectedPosition = rows.FirstOrDefault(row => string.Equals(row.Position.Id, selectedPositionId, StringComparison.Ordinal))
                           ?? (rows.Count > 0 ? rows[0] : null);

        var hasErrors = report.Positions.Any(position => position.Result.Status == TepResultStatus.Error);
        SetStatus(
            "Расчёт завершён: посчитано " + report.CalculatedCount + " из " + report.Positions.Count
            + " позиций, без значения " + report.NotCalculatedCount + "."
            + (string.IsNullOrWhiteSpace(result.ValidationSummary) ? string.Empty : " " + result.ValidationSummary),
            hasErrors ? StatusMessageType.Error : StatusMessageType.Info);

        UpdateEmptyState();
        ShowContourCommand.NotifyCanExecuteChanged();
        RemoveContoursCommand.NotifyCanExecuteChanged();
        BuildAllElementsCommand.NotifyCanExecuteChanged();
        RunCompleted?.Invoke(result);
    }

    /// <summary>
    ///     Clears the table, the summary and the trace; called when the active document changes, so
    ///     results of another document are never shown as if they belonged to the current one.
    /// </summary>
    public void Reset()
    {
        _hasRun = false;
        _report = null;
        SourceDocumentKey = null;

        _suppressCorpusSelect = true;
        try
        {
            _corpusNameByDisplay.Clear();
            Corpora.Clear();
            SelectedCorpus = null;
            HasCorpora = false;
        }
        finally
        {
            _suppressCorpusSelect = false;
        }

        AllRows.ReplaceAll(Array.Empty<TepPositionRowViewModel>());
        Warnings.ReplaceAll(Array.Empty<string>());
        HasWarnings = false;
        OnPropertyChanged(nameof(WarningsText));
        SummaryText = string.Empty;
        SelectedPosition = null;

        _tableFilter?.ClearAllFilters();
        SetStatus(NoRunMessage, StatusMessageType.Info);
        UpdateEmptyState();
        ShowContourCommand.NotifyCanExecuteChanged();
        RemoveContoursCommand.NotifyCanExecuteChanged();
        BuildAllElementsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Copies the last report to the clipboard as tab-separated text for Excel.</summary>
    [RelayCommand]
    private void CopyReport()
    {
        if (_report is null)
        {
            SetStatus("Сначала выполните расчёт: копировать пока нечего.", StatusMessageType.Error);
            return;
        }

        try
        {
            Clipboard.SetText(_report.BuildClipboardText());
            SetStatus("Отчёт скопирован в буфер обмена — вставьте его в Excel.", StatusMessageType.Info);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Tep: не удалось скопировать отчёт в буфер обмена.");
            SetStatus("Не удалось скопировать отчёт: " + exception.Message, StatusMessageType.Error);
        }
    }

    /// <summary>Reads the model and calculates all positions; the model is not changed.</summary>
    [RelayCommand(CanExecute = nameof(CanCalculate))]
    private async Task CalculateAsync()
    {
        var handler = CalculateHandler;
        if (handler is null)
        {
            SetStatus("Расчёт недоступен: окно плагина не подключено к Revit-потоку.", StatusMessageType.Error);
            return;
        }

        IsBusy = true;
        SetStatus("Чтение модели и расчёт ТЭП…", StatusMessageType.Info);
        try
        {
            var settings = _settingsTab.CollectSettings();
            var result = await handler(settings, SelectedCorpus);
            if (result is null)
            {
                SetStatus(
                    "Расчёт отменён: активный документ закрыт или сменился. Откройте окно плагина на нужном документе и повторите расчёт.",
                    StatusMessageType.Error);
                return;
            }

            ShowResult(result);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Tep: не удалось рассчитать ТЭП.");
            SetStatus("Не удалось рассчитать ТЭП: " + exception.Message, StatusMessageType.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    ///     Recalculates the report when another corpus is selected: every corpus has its own ТЭП, and
    ///     the manager recalculates from the snapshot of the last run (the model is not read again).
    /// </summary>
    private async Task SwitchCorpusAsync(string corpus)
    {
        var handler = SelectCorpusHandler;
        if (handler is null || string.Equals(corpus, _report?.Corpus, StringComparison.Ordinal)) return;

        IsBusy = true;
        SetStatus("Пересчёт ТЭП по корпусу «" + corpus + "»…", StatusMessageType.Info);
        try
        {
            var result = await handler(corpus);
            if (result is null)
            {
                RestoreCorpusSelection();
                SetStatus(
                    "Пересчёт по корпусу недоступен: активный документ закрыт или сменился — выполните расчёт заново.",
                    StatusMessageType.Error);
                return;
            }

            ShowResult(result);
        }
        catch (Exception exception)
        {
            RestoreCorpusSelection();
            _logger.LogError(exception, "Tep: не удалось пересчитать ТЭП по корпусу.");
            SetStatus("Не удалось пересчитать ТЭП по корпусу: " + exception.Message, StatusMessageType.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    ///     Применяет выбранный на вкладке «Позиции» метод расчёта к отчёту. Если расчёт ещё не
    ///     выполнялся, выбор просто сохранится в настройках и применится при расчёте; иначе отчёт
    ///     пересчитывается по снимку последнего прогона (модель повторно не читается). Ошибки попадают
    ///     в строку состояния, исключения не пробрасываются.
    /// </summary>
    public async Task ApplySelectedMethodAsync()
    {
        if (RecalculateHandler is null || !_hasRun)
        {
            SetStatus("Метод сохранён: он применится при расчёте.", StatusMessageType.Info);
            return;
        }

        if (IsBusy)
        {
            // Выбор уже сохранён: пересчёт повторится после завершения текущей операции (OnIsBusyChanged),
            // иначе отчёт остался бы посчитанным по прежнему методу.
            _methodApplyPending = true;
            SetStatus("Метод сохранён: дождитесь завершения текущей операции.", StatusMessageType.Info);
            return;
        }

        IsBusy = true;
        SetStatus("Пересчёт ТЭП по выбранному методу расчёта…", StatusMessageType.Info);
        try
        {
            var settings = _settingsTab.CollectSettings();
            var result = await RecalculateHandler(settings);
            if (result is null)
            {
                SetStatus(
                    "Пересчёт по выбранному методу недоступен: активный документ закрыт или сменился — выполните расчёт заново.",
                    StatusMessageType.Error);
                return;
            }

            // ShowResult заменяет таблицу, след и статус и сам поднимает RunCompleted, поэтому
            // «Источники» и «Настройки» получают результат так же, как после обычного расчёта.
            ShowResult(result);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Tep: не удалось пересчитать ТЭП по выбранному методу.");
            SetStatus("Не удалось пересчитать ТЭП по выбранному методу: " + exception.Message, StatusMessageType.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    ///     Returns the corpus list to the corpus the visible report was calculated for: a failed switch
    ///     must not leave the window showing another corpus in the list than in the table.
    /// </summary>
    private void RestoreCorpusSelection()
    {
        _suppressCorpusSelect = true;
        try
        {
            SelectedCorpus = FindCorpusDisplay(_report?.Corpus) ?? (Corpora.Count > 0 ? Corpora[0] : null);
        }
        finally
        {
            _suppressCorpusSelect = false;
        }
    }

    /// <summary>Blocks the calculate command while a run is queued or executing.</summary>
    private bool CanCalculate() => !IsBusy;

    /// <summary>
    ///     Creates temporary check floors by the computed contour of the selected position and selects
    ///     the model elements the contour was built from (slabs and walls), so a reviewer can see both
    ///     the source data and the contour the value was taken from. The Revit work runs on the Revit
    ///     thread inside the manager.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanShowContourInModel))]
    private async Task ShowContourAsync()
    {
        var handler = ShowContourHandler;
        var position = SelectedPosition;
        if (handler is null || position is null)
        {
            SetStatus(
                "Показ контура в модели недоступен: окно плагина не подключено к Revit-потоку.",
                StatusMessageType.Error);
            return;
        }

        IsBusy = true;
        SetStatus("Создание проверочных элементов и выделение в модели…", StatusMessageType.Info);
        try
        {
            ApplyShowContourResult(await handler(position.Position.Id));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Tep: не удалось показать контур в модели.");
            ReportDemonstrationError("Не удалось показать контур в модели: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Removes the check floors the plugin created in the active document.</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveContoursFromModel))]
    private async Task RemoveContoursAsync()
    {
        var handler = RemoveContoursHandler;
        if (handler is null)
        {
            SetStatus(
                "Удаление проверочных перекрытий недоступно: окно плагина не подключено к Revit-потоку.",
                StatusMessageType.Error);
            return;
        }

        IsBusy = true;
        SetStatus("Удаление проверочных элементов…", StatusMessageType.Info);
        try
        {
            ApplyRemoveContoursResult(await handler());
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Tep: не удалось удалить проверочные элементы.");
            ReportDemonstrationError("Не удалось удалить проверочные элементы: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    ///     Строит в активном документе сразу все проверочные элементы расчёта: стены периметра НЧ/ПЧ,
    ///     объёмы этажей и перекрытия по контурам — по выбранным методам позиций. Модель иначе не
    ///     меняется; созданные элементы выделяются, удаляются кнопкой «Удалить построенные элементы».
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanBuildAllElements))]
    private async Task BuildAllElementsAsync()
    {
        var handler = BuildAllElementsHandler;
        if (handler is null)
        {
            SetStatus(
                "Построение проверочных элементов недоступно: окно плагина не подключено к Revit-потоку.",
                StatusMessageType.Error);
            return;
        }

        IsBusy = true;
        SetStatus("Построение всех проверочных элементов…", StatusMessageType.Info);
        try
        {
            ApplyBuildAllElementsResult(await handler());
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Tep: не удалось построить проверочные элементы.");
            ReportDemonstrationError("Не удалось построить проверочные элементы: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    ///     Blocks «Показать контур в модели» before a calculation and for positions without a
    ///     contour, and while another operation is running.
    /// </summary>
    private bool CanShowContourInModel() => _hasRun && !IsBusy && CanShowContour;

    /// <summary>
    ///     Blocks «Удалить проверочные перекрытия» before a calculation and while another operation
    ///     is running: the removal belongs to a reviewed run.
    /// </summary>
    private bool CanRemoveContoursFromModel() => _hasRun && !IsBusy;

    /// <summary>
    ///     Blocks «Построить все проверочные элементы» before a calculation and while another
    ///     operation is running: the elements are built from the reviewed run.
    /// </summary>
    private bool CanBuildAllElements() => _hasRun && !IsBusy;

    private void ApplyShowContourResult(TepContourDemoResult? result)
    {
        if (result is null)
        {
            ReportDemonstrationError("Показ контура в модели недоступен: окно плагина не подключено к Revit-потоку.");
            return;
        }

        if (result.HasError)
        {
            SetStatus("Не удалось показать контур в модели. Подробности — во вкладке «Результаты».", StatusMessageType.Error);
        }
        else
        {
            SetStatus(ShortOperationStatus("Проверочные элементы показаны", result), StatusMessageType.Info);
        }

        NotifyOperationCompleted("Показ контура в модели", result);
    }

    private void ApplyRemoveContoursResult(TepContourDemoResult? result)
    {
        if (result is null)
        {
            ReportDemonstrationError(
                "Удаление проверочных элементов недоступно: окно плагина не подключено к Revit-потоку.");
            return;
        }

        if (result.HasError)
        {
            SetStatus("Не удалось удалить проверочные элементы. Подробности — во вкладке «Результаты».", StatusMessageType.Error);
        }
        else
        {
            SetStatus(ShortOperationStatus("Проверочные элементы удалены", result), StatusMessageType.Info);
        }

        NotifyOperationCompleted("Удаление проверочных элементов", result);
    }

    private void ApplyBuildAllElementsResult(TepContourDemoResult? result)
    {
        if (result is null)
        {
            ReportDemonstrationError(
                "Построение проверочных элементов недоступно: окно плагина не подключено к Revit-потоку.");
            return;
        }

        if (result.HasError)
        {
            SetStatus("Не удалось построить проверочные элементы. Подробности — во вкладке «Результаты».", StatusMessageType.Error);
        }
        else
        {
            SetStatus(ShortOperationStatus("Проверочные элементы построены", result), StatusMessageType.Info);
        }

        NotifyOperationCompleted("Построение проверочных элементов", result);
    }

    /// <summary>
    ///     Короткий статус операции: сколько проверочных элементов осталось в модели и где смотреть
    ///     подробности. Длинные сообщения сервисов (создание типов, перевод старых элементов, коды)
    ///     в строку состояния больше не выводятся — их показывает вкладка «Результаты».
    /// </summary>
    private static string ShortOperationStatus(string action, TepContourDemoResult result)
    {
        int count = result.ModelCounts?.TotalCount ?? result.CreatedCount;
        return action + ": " + count + ". Подробности — во вкладке «Результаты».";
    }

    /// <summary>
    ///     Передаёт результат операции вкладке «Результаты» (сообщения и подсчёт элементов). Вызывается
    ///     на UI-потоке после завершения команды.
    /// </summary>
    private void NotifyOperationCompleted(string label, TepContourDemoResult result) =>
        CheckElementsOperationCompleted?.Invoke(label, result);

    /// <summary>
    ///     Reports a failed operation in the status bar, so the outcome stays visible while the
    ///     selected position is being reviewed.
    /// </summary>
    private void ReportDemonstrationError(string message)
    {
        SetStatus(message, StatusMessageType.Error);
    }

    private static string BuildSummary(TepReport report, TimeSpan duration)
    {
        var corpus = string.IsNullOrEmpty(report.Corpus) ? string.Empty : "корпус: " + report.Corpus + " · ";
        var documents = report.Documents.Count == 0 ? "нет документов" : report.DocumentsSummary;
        var seconds = duration.TotalSeconds.ToString("N1", CultureInfo.CurrentCulture);
        return corpus + documents + " · посчитано " + report.CalculatedCount + " из " + report.Positions.Count
            + " · " + seconds + " с";
    }

    private void UpdateEmptyState()
    {
        IsEmpty = Rows.IsEmpty;
        EmptyMessage = !_hasRun ? NoRunMessage : AllRows.Count == 0 ? NoResultMessage : NoMatchesMessage;
    }

    partial void OnSelectedPositionChanged(TepPositionRowViewModel? value)
    {
        OnPropertyChanged(nameof(CanShowContour));
        ShowContourCommand.NotifyCanExecuteChanged();

        if (value is null)
        {
            TraceHeader = "Проверочный след";
            TraceNote = string.Empty;
            TraceText = TepTraceText.Hint;
            return;
        }

        TraceHeader = "Проверочный след: №" + value.Number + " — " + value.Title;
        TraceNote = value.Note;
        TraceText = value.TraceText;
    }

    partial void OnTraceNoteChanged(string value) => OnPropertyChanged(nameof(TraceHint));

    partial void OnSummaryTextChanged(string value) => OnPropertyChanged(nameof(HasSummary));

    partial void OnHasCorporaChanged(bool value) => OnPropertyChanged(nameof(CanSwitchCorpus));

    partial void OnSelectedCorpusChanged(string? value)
    {
        // The switch comes from the user selecting another corpus; the report update sets the value
        // programmatically and must not recalculate.
        if (_suppressCorpusSelect || value is null || !_hasRun || IsBusy) return;

        if (!_corpusNameByDisplay.TryGetValue(value, out string? corpus)) return;
        _ = SwitchCorpusAsync(corpus);
    }

    /// <summary>
    ///     Подпись корпуса в списке выбора: имя и число элементов снимка. Число элементов показывает,
    ///     что «полноценный» корпус — это десятки тысяч элементов, а не пара случайных элементов связи.
    /// </summary>
    private static string BuildCorpusDisplay(string corpus, IReadOnlyDictionary<string, int> counts)
    {
        if (!counts.TryGetValue(corpus, out int count)) return corpus;

        return corpus + " · " + count.ToString("N0", CultureInfo.CurrentCulture);
    }

    /// <summary>Подпись корпуса в списке по его имени в снимке; <see langword="null" /> — корпуса нет в списке.</summary>
    private string? FindCorpusDisplay(string? corpus)
    {
        if (string.IsNullOrWhiteSpace(corpus)) return null;

        foreach (KeyValuePair<string, string> pair in _corpusNameByDisplay)
        {
            if (string.Equals(pair.Value, corpus, StringComparison.Ordinal)) return pair.Key;
        }

        return null;
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSwitchCorpus));
        CalculateCommand.NotifyCanExecuteChanged();
        ShowContourCommand.NotifyCanExecuteChanged();
        RemoveContoursCommand.NotifyCanExecuteChanged();
        BuildAllElementsCommand.NotifyCanExecuteChanged();

        // Перед сменой метода шла другая операция (расчёт, пересчёт, показ/удаление проверочной
        // геометрии): применяем сохранённый выбор теперь, когда она завершилась.
        if (value || !_methodApplyPending) return;

        _methodApplyPending = false;
        _ = ApplySelectedMethodAsync();
    }
}
