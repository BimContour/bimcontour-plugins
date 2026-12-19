using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Tables;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Tep.ViewModels;

/// <summary>
///     Represents the «Результаты» tab: what the plugin actually built in the active document — the
///     total number of check elements and their count per position code — and the messages of the last
///     build/remove/show operation. The long operation report moved here from the status bar, so the
///     notification after a command stays one short line.
/// </summary>
public sealed partial class TepResultsTabViewModel : StatusViewModelBase
{
    /// <summary>Hint shown instead of the messages table before the first operation.</summary>
    public const string NoOperationMessage =
        "Выполните построение проверочных элементов на вкладке «Расчёт» — сообщения операции появятся здесь.";

    private const string NoCountsMessage =
        "Проверочных элементов в модели нет: постройте их кнопкой «Построить все проверочные элементы» на вкладке «Расчёт».";

    private const string NoCountsYetMessage =
        "Проверочные элементы в модели ещё не посчитаны — нажмите «Обновить».";

    /// <summary>Hint of the «Обновить» button and of the tab itself.</summary>
    public const string TabHint =
        "Показывает, что плагин построил в активном документе: сколько проверочных элементов и по каким "
        + "кодам позиций, а также сообщения последней операции (создание типов, перевод старых элементов, "
        + "предупреждения). Счётчик обновляется после построения/удаления и при открытии окна.";

    private readonly ILogger<TepResultsTabViewModel> _logger;

    private TableFilterController? _countsFilter;
    private TableFilterController? _messagesFilter;
    private bool _hasCounts;
    private bool _hasOperation;
    private bool _isRefreshing;

    [ObservableProperty] private string _summaryText = string.Empty;
    [ObservableProperty] private bool _hasSummary;
    [ObservableProperty] private string _operationText = string.Empty;
    [ObservableProperty] private bool _isCountsEmpty = true;
    [ObservableProperty] private string _countsEmptyMessage = NoCountsYetMessage;
    [ObservableProperty] private bool _isMessagesEmpty = true;
    [ObservableProperty] private string _messagesEmptyMessage = NoOperationMessage;

    /// <summary>Creates the tab view model.</summary>
    /// <param name="logger">The plugin log.</param>
    public TepResultsTabViewModel(ILogger<TepResultsTabViewModel> logger)
    {
        _logger = logger;
        Counts = CollectionViewSource.GetDefaultView(CountRows);
        Messages = CollectionViewSource.GetDefaultView(MessageRows);
    }

    /// <summary>
    ///     Counts the check elements of the active document; provided by the manager, because the model
    ///     is read on the Revit thread. <see langword="null" /> when the window is used without its manager.
    /// </summary>
    public Func<Task<TepCheckElementsReport?>>? RefreshCountsHandler { get; set; }

    /// <summary>Every check element count row, before filtering.</summary>
    public BulkObservableCollection<TepCheckElementRowViewModel> CountRows { get; } = new();

    /// <summary>The filtered check element table; the header filters act on it.</summary>
    public ICollectionView Counts { get; }

    /// <summary>Every message of the last operation, one row each.</summary>
    public BulkObservableCollection<TepOperationMessageRowViewModel> MessageRows { get; } = new();

    /// <summary>The filtered messages table; the header filters act on it.</summary>
    public ICollectionView Messages { get; }

    /// <summary>Wires the check element table's header filters; idempotent.</summary>
    /// <param name="controller">The grid's filter controller.</param>
    public void AttachCountsFilter(TableFilterController controller)
    {
        if (controller is null) throw new ArgumentNullException(nameof(controller));
        if (_countsFilter is not null) return;

        _countsFilter = controller;
        _countsFilter.Changed += (_, _) => UpdateCountsEmptyState();
    }

    /// <summary>Wires the messages table's header filters; idempotent.</summary>
    /// <param name="controller">The grid's filter controller.</param>
    public void AttachMessagesFilter(TableFilterController controller)
    {
        if (controller is null) throw new ArgumentNullException(nameof(controller));
        if (_messagesFilter is not null) return;

        _messagesFilter = controller;
        _messagesFilter.Changed += (_, _) => UpdateMessagesEmptyState();
    }

    /// <summary>
    ///     Recounts the check elements of the active document and refreshes the table and the summary.
    ///     Called when the tab is opened, after a calculation (it builds the perimeter walls and the
    ///     floor volumes) and after every build/remove/show operation.
    /// </summary>
    [RelayCommand]
    public async Task RefreshAsync()
    {
        var handler = RefreshCountsHandler;
        if (handler is null || _isRefreshing) return;

        _isRefreshing = true;
        try
        {
            TepCheckElementsReport? report = await handler();
            if (report is null)
            {
                SetStatus(
                    "Не удалось посчитать проверочные элементы: окно плагина не привязано к активному документу.",
                    StatusMessageType.Error);
                return;
            }

            ShowReport(report);
            SetStatus("Элементов проверки в модели: " + report.TotalCount + ".", StatusMessageType.Info);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Tep: не удалось посчитать проверочные элементы в модели.");
            SetStatus("Не удалось посчитать проверочные элементы: " + exception.Message, StatusMessageType.Error);
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    /// <summary>
    ///     Replaces the check element table and the summary with <paramref name="report" />.
    /// </summary>
    /// <param name="report">The counts of the check elements in the active document.</param>
    public void ShowReport(TepCheckElementsReport? report)
    {
        if (report is null) return;

        _hasCounts = true;
        CountRows.ReplaceAll(BuildRows(report));
        SummaryText = "Элементов проверки в модели: "
                      + report.TotalCount.ToString("N0", CultureInfo.CurrentCulture) + ".";
        HasSummary = true;
        UpdateCountsEmptyState();
    }

    /// <summary>
    ///     Shows the messages of a build/remove/show operation and, when the operation reported them,
    ///     the updated counts of the check elements in the model.
    /// </summary>
    /// <param name="label">The name of the operation for the header and the empty report line.</param>
    /// <param name="result">The result of the operation: messages, error and model counts.</param>
    public void ShowOperation(string label, TepContourDemoResult result)
    {
        if (result is null) throw new ArgumentNullException(nameof(result));

        _hasOperation = true;
        var messages = new List<string>();
        if (!string.IsNullOrWhiteSpace(result.Error)) messages.Add("Ошибка: " + result.Error);
        messages.AddRange(result.Messages);
        if (messages.Count == 0) messages.Add(label + ": операция выполнена, сообщений нет.");

        MessageRows.ReplaceAll(messages.Select(text => new TepOperationMessageRowViewModel(text)).ToList());
        OperationText = label + " · " + DateTime.Now.ToString("HH:mm", CultureInfo.CurrentCulture);
        if (result.ModelCounts is not null) ShowReport(result.ModelCounts);
        UpdateMessagesEmptyState();
    }

    /// <summary>
    ///     Clears the tables, the summary and the messages; called when the active document changes, so
    ///     the results of another document are never shown as if they belonged to the current one.
    /// </summary>
    public void Reset()
    {
        _hasCounts = false;
        _hasOperation = false;
        CountRows.ReplaceAll(Array.Empty<TepCheckElementRowViewModel>());
        MessageRows.ReplaceAll(Array.Empty<TepOperationMessageRowViewModel>());
        SummaryText = string.Empty;
        HasSummary = false;
        OperationText = string.Empty;
        _countsFilter?.ClearAllFilters();
        _messagesFilter?.ClearAllFilters();
        SetStatus("Проверочные элементы в модели ещё не посчитаны.", StatusMessageType.Info);
        UpdateCountsEmptyState();
        UpdateMessagesEmptyState();
    }

    /// <summary>Rows of the counts table: one row per position code and category of the report.</summary>
    private static List<TepCheckElementRowViewModel> BuildRows(TepCheckElementsReport report)
    {
        var rows = new List<TepCheckElementRowViewModel>(report.Counts.Count);
        foreach (TepCheckElementCount count in report.Counts)
        {
            TepCheckElementCode? code = TepCheckElementCatalog.FindByCode(count.Code);
            string position = code is null
                ? "Старые проверочные элементы (без кода)"
                : TepPositionCatalog.Find(code.PositionId)?.Title ?? code.Title;
            rows.Add(new TepCheckElementRowViewModel(count.Code ?? "—", position, count.CategoryName, count.Count));
        }

        return rows;
    }

    private void UpdateCountsEmptyState()
    {
        IsCountsEmpty = Counts.IsEmpty;
        CountsEmptyMessage = _hasCounts ? NoCountsMessage : NoCountsYetMessage;
    }

    private void UpdateMessagesEmptyState()
    {
        IsMessagesEmpty = Messages.IsEmpty;
        MessagesEmptyMessage = _hasOperation ? "Все сообщения скрыты фильтрами." : NoOperationMessage;
    }
}
