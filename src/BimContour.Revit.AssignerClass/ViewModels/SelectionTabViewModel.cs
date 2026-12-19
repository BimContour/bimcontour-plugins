using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     Represents the «Выбор» tab: the snapshot of the document's element types and the checkboxes
///     that choose the types for the AI run. The code is a type parameter, so a row is a type with the
///     number of its instances, not one row per element. The shared table behaviour (filters, selection
///     in Revit, empty state) lives in <see cref="ResultsTableViewModel{TRow}" />; this view model adds
///     the collection run, the grouping commands and its own status line.
/// </summary>
public sealed partial class SelectionTabViewModel : ResultsTableViewModel<SelectionRowViewModel>
{
    private readonly RevitTaskExecutor _revit;
    private readonly ElementSnapshotService _snapshot;
    private readonly ExcludedCategoryService _excludedWriter;
    private readonly ExcludedElementService _autoExclusions;
    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly NotificationService _notification;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<SelectionTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly SelectAllTracker<SelectionRowViewModel> _selectAll;

    private UIApplication? _uiApplication;

    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private StatusMessageType _statusMessageType = StatusMessageType.Info;

    /// <summary>
    ///     The header's master checkbox: true when every row is checked, false when none is and
    ///     null (indeterminate) when only some are. Setting true or false checks or unchecks every
    ///     row.
    /// </summary>
    [ObservableProperty] private bool? _isAllSelected;

    /// <summary>
    ///     Raised after the table has been rebuilt. The view resets its group checkboxes then: they
    ///     do not track row state, but must not stay checked from the previous snapshot.
    /// </summary>
    public event Action? RowsRebuilt;

    public SelectionTabViewModel(
        RevitTaskExecutor revit,
        ElementSnapshotService snapshot,
        ExcludedCategoryService excludedWriter,
        ExcludedElementService autoExclusions,
        JsonSettingsStore<AppSettings> settings,
        NotificationService notification,
        AssignmentPipelineService pipeline,
        PreviewTabViewModel preview,
        ProgressWindowService progress,
        ILogger<SelectionTabViewModel> logger)
        : base(
            revit,
            noRunMessage: "Нажмите «Собрать типы», чтобы заполнить таблицу.",
            otherDocumentMessage: "Результаты принадлежат другому документу.")
    {
        _revit = revit;
        _snapshot = snapshot;
        _excludedWriter = excludedWriter;
        _autoExclusions = autoExclusions;
        _settings = settings;
        _notification = notification;
        _pipeline = pipeline;
        _preview = preview;
        _progress = progress;
        _logger = logger;

        // The pipeline outlives this view model and is the single source of the run flag; the
        // conversion to command availability happens here.
        pipeline.PropertyChanged += OnPipelinePropertyChanged;

        // A run must not start while the preview is writing: the write reassigns element types,
        // so a snapshot collected under it (or a run started from it) would classify stale ids.
        preview.PropertyChanged += OnPreviewPropertyChanged;
        _selectAll = new SelectAllTracker<SelectionRowViewModel>(
            row => row.IsSelected,
            (row, value) => row.IsSelected = value,
            value => IsAllSelected = value);
    }

    /// <summary>Whether the status message reports an error, so the view shows the warning icon.</summary>
    public bool IsStatusError => StatusMessageType == StatusMessageType.Error;

    /// <summary>Binds the tab to the active document; called on every window open.</summary>
    public void Initialize(UIApplication uiApplication)
    {
        Attach(uiApplication);
        _uiApplication = uiApplication;

        // The exclusion picker needs the document's categories; the window opens from the external
        // command, so the Revit thread is available here.
        try
        {
            LoadCategories(uiApplication.ActiveUIDocument?.Document);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "AssignerClass: не удалось прочитать категории документа.");
        }
    }

    /// <summary>
    ///     Collects the current document's element types and replaces the table contents. The snapshot
    ///     is built on the Revit thread; the table is filled in one UI-thread update, so a model with
    ///     tens of thousands of types does not freeze the window per row.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCollect))]
    private void Collect()
    {
        var uiApplication = _uiApplication;
        if (uiApplication?.ActiveUIDocument is null)
        {
            SetStatus("Откройте документ, чтобы собрать типы.", StatusMessageType.Error);
            return;
        }

        if (IsCollecting) return;

        var settings = _settings.Load();
        var parameterName = settings.ParameterName ?? string.Empty;
        var excludedCategories = ExcludedCategoryNames.Normalize(settings.ExcludedCategories);
        SetStatus("Сбор типов…", StatusMessageType.Info);

        PostCollect(uiApplication, parameterName, excludedCategories, null, afterWrite: false);
    }

    /// <summary>
    ///     Rebuilds the table after the preview wrote codes into the model. The snapshot is stale: the
    ///     element types and their codes changed, and the rows' checked state is carried over by type
    ///     id (the code is a type parameter, so the type is the stable identity of a row).
    /// </summary>
    public void RefreshPreservingSelection()
    {
        var uiApplication = _uiApplication;
        if (uiApplication?.ActiveUIDocument is null) return;

        var selectedTypeKeys = new HashSet<string>(
            AllRows.Where(row => row.IsSelected).Select(row => row.TypeKey), StringComparer.Ordinal);
        var settings = _settings.Load();
        var parameterName = settings.ParameterName ?? string.Empty;
        var excludedCategories = ExcludedCategoryNames.Normalize(settings.ExcludedCategories);

        PostCollect(uiApplication, parameterName, excludedCategories, selectedTypeKeys, afterWrite: true);
    }

    /// <summary>
    ///     Queues a collection and marks it as pending, so a run cannot swap the rows under a
    ///     collection that has not finished yet.
    /// </summary>
    private void PostCollect(
        UIApplication uiApplication,
        string parameterName,
        IReadOnlyList<string> excludedCategories,
        HashSet<string>? selectedTypeKeys,
        bool afterWrite)
    {
        IsCollecting = true;
        _revit.Post(() => CollectOnRevitThread(
            uiApplication, parameterName, excludedCategories, selectedTypeKeys, afterWrite));
    }

    private void CollectOnRevitThread(
        UIApplication uiApplication,
        string parameterName,
        IReadOnlyList<string> excludedCategories,
        HashSet<string>? selectedTypeKeys,
        bool afterWrite)
    {
        try
        {
            var document = uiApplication.ActiveUIDocument?.Document;
            if (document is null)
            {
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus("Откройте документ, чтобы собрать типы.", StatusMessageType.Error));
                return;
            }

            // The excluded categories are left out of the AI snapshot; their elements never reach the
            // table and their types receive the stub code right away, in one transaction. The same
            // happens to the types the automatic rules exclude (openings, railing supports, finishing
            // build-ups, elements without geometry or location). A failed stub write must not discard
            // the collection: the table is shown with the error in the summary.
            var snapshot = _snapshot.Build(document, parameterName, excludedCategories);
            var (excludedOutcome, excludedError) =
                ApplyExcludedCategories(document, excludedCategories, parameterName);
            var (autoOutcome, autoError) = ApplyAutoExclusions(document, snapshot, parameterName);
            var documentKey = DocumentKey(document);
            var rows = snapshot.Types.Select(type => new SelectionRowViewModel(type)).ToList();
            var restored = RestoreSelection(rows, selectedTypeKeys);

            _dispatcher.InvokeIfNeeded(() => ShowSnapshot(
                snapshot, documentKey, rows, restored, afterWrite, parameterName,
                excludedCategories, excludedOutcome, excludedError, autoOutcome, autoError));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "AssignerClass: не удалось собрать типы модели.");
            _dispatcher.InvokeIfNeeded(() =>
                SetStatus($"Не удалось собрать типы: {exception.Message}", StatusMessageType.Error));
            _notification.Error($"Не удалось собрать типы: {exception.Message}");
        }
        finally
        {
            _dispatcher.InvokeIfNeeded(() => IsCollecting = false);
        }
    }

    /// <summary>
    ///     Writes the stub code into the excluded categories' types. The write is reported through the
    ///     outcome; its failure is returned as a message instead of aborting the collection.
    /// </summary>
    private (ExcludedCategoryOutcome Outcome, string? Error) ApplyExcludedCategories(
        Document document,
        IReadOnlyList<string> excludedCategories,
        string parameterName)
    {
        try
        {
            return (_excludedWriter.Apply(document, excludedCategories, parameterName), null);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception, "AssignerClass: не удалось записать код 999 в категории-исключения.");
            return (ExcludedCategoryOutcome.Empty,
                $"Не удалось записать код 999 в категории-исключения: {exception.Message}");
        }
    }

    /// <summary>
    ///     Replaces the table with a freshly collected snapshot on the UI thread. The summary names
    ///     the write when the refresh follows one, so the user sees why the table changed; the
    ///     excluded categories' stub-code pass is reported next to it.
    /// </summary>
    private void ShowSnapshot(
        ElementSnapshot snapshot,
        string? documentKey,
        IReadOnlyList<SelectionRowViewModel> rows,
        int restored,
        bool afterWrite,
        string parameterName,
        IReadOnlyList<string> excludedCategories,
        ExcludedCategoryOutcome excludedOutcome,
        string? excludedError,
        AutoExclusionOutcome autoOutcome,
        string? autoError)
    {
        _lastSkippedCount = snapshot.SkippedCount;
        _lastMissingParameterCount = snapshot.MissingParameterCount;
        _snapshotParameterName = parameterName;
        ShowRows(rows, documentKey);
        _selectAll.Track(rows);
        RowsRebuilt?.Invoke();

        var summary = afterWrite
            ? $"Таблица обновлена после записи: собрано {snapshot.Types.Count} типов " +
              $"({snapshot.InstanceCount} элементов), отмечено {restored}."
            : SummaryText(snapshot);
        var autoSummary = autoError ?? AutoExclusionSummary(snapshot, autoOutcome, afterWrite);
        if (autoSummary.Length > 0) summary += " " + autoSummary;
        var excludedSummary = excludedError
            ?? ExcludedSummary(excludedCategories, excludedOutcome, afterWrite);
        if (excludedSummary.Length > 0) summary += " " + excludedSummary;

        SetStatus(
            summary,
            excludedError is not null || excludedOutcome.FailedElements > 0
                || autoError is not null || autoOutcome.FailedTypes > 0
                ? StatusMessageType.Error
                : StatusMessageType.Info);
    }

    /// <summary>
    ///     The automatic-exclusion half of the collection summary: which rules removed the types and
    ///     how many of them received the stub code in this pass. The counts come from the snapshot, so
    ///     the summary explains the rows the user cannot see.
    /// </summary>
    private static string AutoExclusionSummary(
        ElementSnapshot snapshot,
        AutoExclusionOutcome outcome,
        bool afterWrite)
    {
        if (snapshot.ExcludedTypes.Count == 0) return string.Empty;

        if (afterWrite && outcome.MarkedTypes == 0 && outcome.FailedTypes == 0) return string.Empty;

        var reasons = new List<string>();
        foreach (var reason in new[]
                 {
                     ElementExclusionReason.Opening,
                     ElementExclusionReason.RailingSupport,
                     ElementExclusionReason.FinishBuildUp,
                     ElementExclusionReason.NoGeometry
                 })
        {
            var count = snapshot.ExcludedTypes.Count(type => type.Reason == reason);
            if (count > 0) reasons.Add($"{ElementExclusionRules.Describe(reason)} — {count}");
        }

        var alreadyStub = snapshot.ExcludedTypes
            .Count(type => type.Reason == ElementExclusionReason.AlreadyStub);
        if (alreadyStub > 0) reasons.Add($"уже 999 — {alreadyStub}");

        var parts = new List<string>
        {
            $"типов {outcome.ExcludedTypes} ({outcome.ExcludedInstances} элем.)"
        };
        if (reasons.Count > 0) parts.Add(string.Join(", ", reasons));
        if (outcome.MarkedTypes > 0) parts.Add($"код 999 записан {outcome.MarkedTypes} тип.");
        if (outcome.FailedTypes > 0) parts.Add($"ошибок записи — {outcome.FailedTypes}");

        var text = "Автоисключения: " + string.Join("; ", parts) + ".";
        if (outcome.MarkedTypes > 0) text += " Сохраните документ.";
        return text;
    }

    /// <summary>
    ///     Writes the stub code into the types the automatic rules excluded from the classification.
    ///     The write is reported through the outcome; its failure is returned as a message instead of
    ///     aborting the collection.
    /// </summary>
    private (AutoExclusionOutcome Outcome, string? Error) ApplyAutoExclusions(
        Document document,
        ElementSnapshot snapshot,
        string parameterName)
    {
        if (snapshot.ExcludedTypes.Count == 0) return (AutoExclusionOutcome.Empty, null);

        try
        {
            return (_autoExclusions.Apply(document, snapshot.ExcludedTypes, parameterName), null);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception, "AssignerClass: не удалось записать код 999 в автоматически исключённые типы.");
            return (AutoExclusionOutcome.Empty,
                $"Не удалось записать код 999 в исключённые правила типы: {exception.Message}");
        }
    }

    /// <summary>
    ///     The stub-code half of the collection summary. A refresh after the AI write usually finds
    ///     every excluded type already stamped, so that pass leaves the write status untouched.
    /// </summary>
    private static string ExcludedSummary(
        IReadOnlyList<string> excludedCategories,
        ExcludedCategoryOutcome outcome,
        bool afterWrite)
    {
        if (excludedCategories.Count == 0) return string.Empty;

        if (outcome.ExcludedElements == 0)
            return "Категории-исключения: элементов отмеченных категорий в модели нет.";

        if (afterWrite && outcome.MarkedElements == 0 && outcome.FailedElements == 0) return string.Empty;

        var parts = new List<string>();
        if (outcome.MarkedElements > 0)
            parts.Add($"код 999 записан {outcome.MarkedElements} элем. ({outcome.TypesWritten} тип.)");
        if (outcome.AlreadyMarked > 0) parts.Add($"уже был у {outcome.AlreadyMarked} элем.");
        if (outcome.WithoutType > 0) parts.Add($"не назначено: {outcome.WithoutType} элем. без типа");
        if (outcome.WithoutParameter > 0)
            parts.Add($"не назначено: {outcome.WithoutParameter} элем. без параметра кода");
        if (outcome.FailedElements > 0) parts.Add($"ошибок записи — {outcome.FailedElements}");

        var text = "Категории-исключения: " + string.Join(", ", parts) + ".";
        if (outcome.MarkedElements > 0) text += " Сохраните документ.";
        return text;
    }

    /// <summary>
    ///     Re-checks the rows whose type id was checked before a refresh. Types that the new snapshot
    ///     no longer collects simply do not appear.
    /// </summary>
    private static int RestoreSelection(
        IReadOnlyList<SelectionRowViewModel> rows,
        HashSet<string>? selectedTypeKeys)
    {
        if (selectedTypeKeys is null || selectedTypeKeys.Count == 0) return 0;

        var restored = 0;
        foreach (var row in rows)
        {
            if (!selectedTypeKeys.Contains(row.TypeKey)) continue;

            row.IsSelected = true;
            restored++;
        }

        return restored;
    }

    private static string SummaryText(ElementSnapshot snapshot)
    {
        var text = $"Собрано {snapshot.Types.Count} типов ({snapshot.InstanceCount} элементов).";
        if (snapshot.SkippedCount > 0) text += $" Пропущено: {snapshot.SkippedCount} элем.";
        if (snapshot.MissingParameterCount > 0)
            text += $" Без параметра кода: {snapshot.MissingParameterCount} элем.";

        return text;
    }

    /// <summary>The summary belongs to the last snapshot, so a document switch clears it.</summary>
    protected override void OnReset()
    {
        _selectAll.Track(Array.Empty<SelectionRowViewModel>());
        SetStatus(string.Empty, StatusMessageType.Info);
    }

    partial void OnIsAllSelectedChanged(bool? value) => _selectAll.Apply(value);

    /// <summary>The rows are types: the action shows every instance of the selected types.</summary>
    protected override ICollection<ElementId> GetExistingElementIds(
        Document document,
        IReadOnlyList<SelectionRowViewModel> rows) =>
        rows.SelectMany(row => row.InstanceIds)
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
}
