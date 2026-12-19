using System.Windows.Data;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     Represents the «Предпросмотр» tab: the write plan built from the last AI run, with «Было»,
///     «Стало» and the planned status per element, and the write step that applies the plan in one
///     Revit transaction. The shared table behaviour (filters, selection in Revit, empty state)
///     lives in <see cref="ResultsTableViewModel{TRow}" />.
/// </summary>
public sealed partial class PreviewTabViewModel : ResultsTableViewModel<PreviewRowViewModel>
{
    private readonly RevitTaskExecutor _revit;
    private readonly CodeWriter _codeWriter;
    private readonly InputPromptService _inputPrompt;
    private readonly NotificationService _notification;
    private readonly ProgressWindowService _progress;
    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly ILogger<PreviewTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly SelectAllTracker<PreviewRowViewModel> _selectAll;

    private UIApplication? _uiApplication;

    /// <summary>
    ///     Whether the current plan has already been applied. A repeated apply would duplicate the
    ///     same types again; the user has to re-run the assignment to get a fresh plan.
    /// </summary>
    private bool _planApplied;

    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private StatusMessageType _statusMessageType = StatusMessageType.Info;
    [ObservableProperty] private bool _isWriting;

    /// <summary>
    ///     The header's master checkbox: true when every row is checked, false when none is and
    ///     null (indeterminate) when only some are. Setting true or false checks or unchecks every
    ///     row.
    /// </summary>
    [ObservableProperty] private bool? _isAllSelected;

    /// <summary>
    ///     Raised after the table has been rebuilt. The view resets its group checkboxes then: they
    ///     do not track row state, but must not stay checked from the previous run.
    /// </summary>
    public event Action? RowsRebuilt;

    public PreviewTabViewModel(
        RevitTaskExecutor revit,
        CodeWriter codeWriter,
        InputPromptService inputPrompt,
        NotificationService notification,
        ProgressWindowService progress,
        JsonSettingsStore<AppSettings> settings,
        ILogger<PreviewTabViewModel> logger)
        : base(
            revit,
            noRunMessage: "Запустите назначение на вкладке «Выбор», чтобы заполнить предпросмотр.",
            otherDocumentMessage: "Предпросмотр принадлежит другому документу.")
    {
        _revit = revit;
        _codeWriter = codeWriter;
        _inputPrompt = inputPrompt;
        _notification = notification;
        _progress = progress;
        _settings = settings;
        _logger = logger;
        _selectAll = new SelectAllTracker<PreviewRowViewModel>(
            row => row.IsSelected,
            (row, value) => row.IsSelected = value,
            value => IsAllSelected = value);
    }

    /// <summary>Raised on the UI thread after the plan has been written into the model.</summary>
    public event Action? WriteCompleted;

    /// <summary>The last run's outcome, or <see langword="null" /> before the first run.</summary>
    public AssignmentRunResult? Result { get; private set; }

    /// <summary>The write plan built from the last run, or <see langword="null" /> before it.</summary>
    public WritePlan? Plan { get; private set; }

    /// <summary>Whether the status message reports an error, so the view shows the warning icon.</summary>
    public bool IsStatusError => StatusMessageType == StatusMessageType.Error;

    /// <summary>Binds the tab to the active document; called on every window open.</summary>
    public void Initialize(UIApplication uiApplication)
    {
        Attach(uiApplication);
        _uiApplication = uiApplication;
    }

    /// <summary>
    ///     Builds the preview from the run outcome: one row per classified element type, in the order
    ///     the types were met, with the planned «Было/Стало» codes and status and the number of the
    ///     type's instances. A run stopped by the user carries only the finished batches, so the
    ///     preview shows exactly what can be written. Called on the UI thread by the run pipeline's
    ///     completion handler.
    /// </summary>
    public void SetAssignments(AssignmentRunResult result)
    {
        if (result is null) throw new ArgumentNullException(nameof(result));

        Result = result;
        _planApplied = false;
        var documentKey = result.DocumentKey ?? ActiveDocumentKey;

        if (result.Error is not null)
        {
            Plan = WritePlanner.Build(Array.Empty<(ElementDescriptor, string?)>());
            ShowPreviewRows(Array.Empty<PreviewRowViewModel>(), documentKey);
            SetStatus(result.Error, StatusMessageType.Error);
            WriteCommand.NotifyCanExecuteChanged();
            return;
        }

        var plan = WritePlanner.Build(result.Assignments, _settings.Load().OverwriteTypeCodes);
        Plan = plan;

        ShowPreviewRows(BuildTypeRows(plan, result), documentKey);

        var status = StatusPrefix(result) + PreviewSummary(AssignApplySummary.From(plan), result);

        SetStatus(status, StatusMessageType.Info);
        WriteCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    ///     Collapses the per-instance plan back into one row per type, in the order the types were met.
    ///     The table shows types because the code is a type parameter; the rows keep the instance
    ///     descriptors for the write expansion.
    /// </summary>
    private static IReadOnlyList<PreviewRowViewModel> BuildTypeRows(
        WritePlan plan,
        AssignmentRunResult result)
    {
        var planRows = new Dictionary<long, WritePlanRow>(plan.Rows.Count);
        foreach (var row in plan.Rows) planRows[row.ElementId] = row;

        var order = new List<string>();
        var byType = new Dictionary<string, List<ElementDescriptor>>(StringComparer.Ordinal);

        foreach (var (descriptor, _) in result.Assignments)
        {
            if (!byType.TryGetValue(descriptor.TypeId, out var instances))
            {
                instances = new List<ElementDescriptor>();
                byType.Add(descriptor.TypeId, instances);
                order.Add(descriptor.TypeId);
            }

            instances.Add(descriptor);
        }

        var rows = new List<PreviewRowViewModel>(order.Count);
        foreach (var typeId in order)
        {
            var instances = byType[typeId];
            var representative = instances[0];
            if (!planRows.TryGetValue(representative.ElementId, out var planRow)) continue;

            rows.Add(new PreviewRowViewModel(representative, planRow, instances));
        }

        return rows;
    }

    /// <summary>
    ///     The run-scope note in front of the plan summary: how much of the selection a stopped run
    ///     covered. Without it a partial plan would read as a complete one.
    /// </summary>
    private static string StatusPrefix(AssignmentRunResult result)
    {
        if (result.WasStopped)
        {
            return $"Прогон остановлен: классифицировано {result.ProcessedCount} из " +
                   $"{result.TotalCount} элементов (типов {result.ProcessedUnitCount} из " +
                   $"{result.UnitCount}). ";
        }

        return $"По типам: {result.UnitCount} типов на {result.TotalCount} элементов. ";
    }

    /// <summary>
    ///     Replaces the table and re-arms the master and group checkboxes: the previous run's check
    ///     state does not apply to the new rows.
    /// </summary>
    private void ShowPreviewRows(IReadOnlyList<PreviewRowViewModel> rows, string? documentKey)
    {
        ShowRows(rows, documentKey);
        _selectAll.Track(rows);
        RowsRebuilt?.Invoke();
    }

    /// <summary>
    ///     The largest table that can be grouped; the limit mirrors the «Выбор» tab and exists for
    ///     the same reason: regrouping a huge table regenerates every group container and the
    ///     memory pressure took Revit down natively.
    /// </summary>
    private const int MaxGroupingRows = 50_000;

    /// <summary>
    ///     Groups the table by the property behind the clicked column; the column header context
    ///     menu passes the column's sort member path.
    /// </summary>
    [RelayCommand]
    private void GroupBy(string? propertyName)
    {
        if (string.IsNullOrWhiteSpace(propertyName)) return;

        if (AllRows.Count > MaxGroupingRows)
        {
            SetStatus(
                $"Группировка недоступна: в таблице {AllRows.Count} строк (лимит {MaxGroupingRows}).",
                StatusMessageType.Error);
            return;
        }

        Rows.GroupDescriptions.Clear();
        Rows.GroupDescriptions.Add(new PropertyGroupDescription(propertyName));
    }

    /// <summary>Removes the grouping; the table returns to a flat list.</summary>
    [RelayCommand]
    private void Ungroup() => Rows.GroupDescriptions.Clear();

    /// <summary>Applies a group header checkbox to every row in the group, including nested groups.</summary>
    public void SetGroupSelection(CollectionViewGroup? group, bool isSelected)
    {
        if (group is null) return;

        var rows = new List<PreviewRowViewModel>();
        CollectGroupRows(group, rows);
        _selectAll.ApplyTo(rows, isSelected);
    }

    private static void CollectGroupRows(CollectionViewGroup group, List<PreviewRowViewModel> rows)
    {
        foreach (var item in group.Items)
        {
            switch (item)
            {
                case PreviewRowViewModel row:
                    rows.Add(row);
                    break;
                case CollectionViewGroup nested:
                    CollectGroupRows(nested, rows);
                    break;
            }
        }
    }

    /// <summary>The preview belongs to the last run, so a document switch drops it.</summary>
    protected override void OnReset()
    {
        Result = null;
        Plan = null;
        _planApplied = false;
        IsWriting = false;
        _selectAll.Track(Array.Empty<PreviewRowViewModel>());
        SetStatus(string.Empty, StatusMessageType.Info);
        WriteCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsAllSelectedChanged(bool? value) => _selectAll.Apply(value);

    /// <summary>
    ///     The rows are types: the action shows every instance of the selected types, and elements that
    ///     no longer exist are dropped.
    /// </summary>
    protected override ICollection<ElementId> GetExistingElementIds(
        Document document,
        IReadOnlyList<PreviewRowViewModel> rows) =>
        rows.SelectMany(row => row.Instances)
            .Select(instance => instance.ElementId)
            .Distinct()
            .Select(id => id.ToElementId())
            .Where(id => id.ToElement(document) is not null)
            .ToList();

    protected override void LogSelectionError(Exception exception) =>
        _logger.LogError(exception, "AssignerClass: не удалось выделить элементы в Revit.");

    private void SetStatus(string message, StatusMessageType type)
    {
        StatusMessage = message;
        StatusMessageType = type;
    }

    partial void OnStatusMessageTypeChanged(StatusMessageType value) =>
        OnPropertyChanged(nameof(IsStatusError));

    partial void OnIsWritingChanged(bool value) => WriteCommand.NotifyCanExecuteChanged();
}
