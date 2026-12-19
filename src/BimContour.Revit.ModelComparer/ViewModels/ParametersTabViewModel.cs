using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.ModelComparer.Core.Classification;
using BimContour.Revit.ModelComparer.Core.Comparison;
using BimContour.Revit.ModelComparer.Core.Parameters;
using BimContour.Revit.ModelComparer.Models;
using BimContour.Revit.ModelComparer.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Tables;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace BimContour.Revit.ModelComparer.ViewModels;

/// <summary>
///     Represents the «Параметры» tab: the required parameters of a classification code that is
///     equal in both models, or of the matched rooms, whose table block carries no code. The rows
///     are the matched pairs plus the elements of the code — or the rooms — that exist in one model
///     only, with the status «Только в старой» or «Только в новой». The requirements come from the
///     classifier table, the values are read from the old and the new model per matched pair and from the
///     only existing model per one-sided element; the table shows a changed pair as «было → стало».
///     The rows are filtered by the column headers; the commands fall back to the rows visible under
///     the filters. For the room rows the tab also totals the room area of the matched pairs. The
///     tab is read-only: nothing is written to the models.
/// </summary>
public sealed partial class ParametersTabViewModel : ObservableObject
{
    private const string NoRunMessage = "Выполните сравнение, чтобы увидеть обязательные параметры.";
    private const string NoMatchesMessage = "Ничего не найдено по заданным фильтрам.";
    private const string NoVisibleRowsMessage = "Фильтры скрыли все строки — выделять нечего.";
    private const string NoMatchedCodesMessage =
        "Сопоставленных кодов нет — сравните модели с одинаковым кодом классификатора.";
    private const string NoTableMessage = "Выберите таблицу параметров…";
    private const string NoRoomsMessage = "Сопоставленных помещений в отчёте нет.";
    private const string RoomNoTableMessage = "Таблица не выбрана — показаны только площади помещений";
    private const string RoomNoParametersMessage =
        "В таблице нет обязательных параметров для помещений — показаны только площади помещений.";
    private const string NoApplicationMessage = "Окно плагина не привязано к Revit — откройте его заново.";
    private const string NoOriginalElementsMessage = "В старой модели нет элементов для выделения.";
    private const string NoModifiedElementsMessage = "В новой модели нет элементов для выделения.";
    private const string NoRoomsReadMessage = "Не удалось прочитать параметры помещений.";
    private const string LinkedElementsNote =
        "Связи в сравнении учтены; вкладка «Параметры» показывает только элементы своих моделей.";

    private static readonly IReadOnlyDictionary<long, ElementParameterValues> NoValues =
        new Dictionary<long, ElementParameterValues>();

    private readonly ModelParameterReader _parameterReader;
    private readonly RevitTaskExecutor _revit;
    private readonly ModelSelectionService _selectionService;
    private readonly ILogger<ParametersTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private IReadOnlyList<MatchedElementPair> _pairs = Array.Empty<MatchedElementPair>();

    /// <summary>
    ///     The reported elements that exist in one model only and belong to the compared models
    ///     themselves: their ids address their own document, so their parameters are read there.
    /// </summary>
    private IReadOnlyList<ComparisonRow> _oneSidedRows = Array.Empty<ComparisonRow>();

    private IReadOnlyList<ParameterRowViewModel> _selectedRows = Array.Empty<ParameterRowViewModel>();
    private ComparisonRunResult? _run;
    private ParameterRequirementTable? _requirementTable;
    private TableFilterController? _tableFilter;
    private UIApplication? _uiApplication;
    private string? _tableReadError;

    /// <summary>
    ///     The empty-state text of the current row request: the read in progress, the reason there are
    ///     no rows (no pairs for the code, no matched rooms) or the read failure. It outranks the
    ///     state-derived text, so a filter change cannot replace a read error with «различий нет».
    /// </summary>
    private string? _rowsNotice;

    private bool _hasRun;
    private bool _suppressCodeChange;
    private int _rowsRequest;
    private int _tableLoadRequest;

    [ObservableProperty] private string _tableFilePath = string.Empty;
    [ObservableProperty] private CodeOption? _selectedCode;
    [ObservableProperty] private IReadOnlyList<string> _parameterNames = Array.Empty<string>();
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _hasReport;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _emptyMessage = NoRunMessage;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isError;
    [ObservableProperty] private string _selectionMessage = string.Empty;
    [ObservableProperty] private bool _isSelectionError;
    [ObservableProperty] private bool _hasAreaTotals;
    [ObservableProperty] private string _areaTotalsText = string.Empty;

    /// <summary>Creates the tab view model.</summary>
    /// <param name="parameterReader">Reads the parameter values and the room areas of the pairs from both models.</param>
    /// <param name="revit">Runs the parameter read and the selection on the Revit main thread.</param>
    /// <param name="selectionService">Selects the rows' elements in the old or the new model.</param>
    /// <param name="logger">The plugin log.</param>
    public ParametersTabViewModel(
        ModelParameterReader parameterReader,
        RevitTaskExecutor revit,
        ModelSelectionService selectionService,
        ILogger<ParametersTabViewModel> logger)
    {
        _parameterReader = parameterReader;
        _revit = revit;
        _selectionService = selectionService;
        _logger = logger;
        Rows = CollectionViewSource.GetDefaultView(AllRows);
    }

    /// <summary>
    ///     Raised when the required parameters of the selected code change, so the view rebuilds its
    ///     dynamic columns. The columns follow <see cref="ParameterNames" />.
    /// </summary>
    public event Action? ParameterColumnsChanged;

    /// <summary>
    ///     The codes of the matched pairs whose classification code is equal in both models, plus the
    ///     room item when the comparison has matched rooms.
    /// </summary>
    public ObservableCollection<CodeOption> Codes { get; } = new();

    /// <summary>Every row of the selected code, before filtering.</summary>
    public BulkObservableCollection<ParameterRowViewModel> AllRows { get; } = new();

    /// <summary>The filtered view bound to the table.</summary>
    public ICollectionView Rows { get; }

    /// <summary>
    ///     Keeps the UI application the parameter read and the selection work against; called on
    ///     every window open, because both operations go through the live Revit session.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    /// <summary>
    ///     Wires the table's header filters: every filter change refreshes the empty state and the
    ///     rows the selection commands act on. A new controller replaces the previous subscription.
    /// </summary>
    /// <param name="controller">The filter controller of the parameters grid.</param>
    public void AttachTableFilter(TableFilterController controller)
    {
        if (ReferenceEquals(_tableFilter, controller)) return;

        if (_tableFilter is not null) _tableFilter.Changed -= OnTableFilterChanged;

        _tableFilter = controller;
        _tableFilter.Changed += OnTableFilterChanged;
    }

    private void OnTableFilterChanged(object? sender, EventArgs args) => _dispatcher.InvokeIfNeeded(UpdateEmptyState);

    /// <summary>
    ///     Replaces the codes and the rows with the result of a new comparison. The rows read the
    ///     required parameters of the selected code, or of the matched rooms, from the old and the new
    ///     model on the Revit thread; the table fills when the read completes.
    /// </summary>
    /// <param name="result">The comparison result with the matched pairs and the document keys.</param>
    /// <exception cref="ArgumentNullException"><paramref name="result" /> is <see langword="null" />.</exception>
    public void ShowReport(ComparisonRunResult result)
    {
        if (result is null) throw new ArgumentNullException(nameof(result));

        _run = result;
        _hasRun = true;
        HasReport = true;
        _rowsNotice = null;

        // The tab compares the required parameters of the compared models' own elements only: the id
        // of a linked element addresses the linked document, so its parameters are neither read nor
        // selected. The report keeps every matched pair for the other tabs.
        _pairs = result.Report.MatchedPairs
            .Where(pair => !pair.Modified.IsFromLink)
            .ToList();

        // The elements without a pair are shown for their code as well; the linked ones are excluded
        // for the same reason as the linked pairs.
        _oneSidedRows = result.Report.Rows
            .Where(row => row.Kind is ComparisonRowKind.OnlyInOriginal or ComparisonRowKind.OnlyInModified)
            .Where(row => !row.IsFromLink)
            .ToList();

        ++_rowsRequest;
        IsBusy = false;
        RebuildCodes();
        SetSelectionMessage(string.Empty, false);

        if (Codes.Count == 0)
        {
            ApplyParameterNames(Array.Empty<string>());
            ClearRows();
            ResetAreaTotals();
            SetStatus(StatusWithLinksNote(NoMatchedCodesMessage), false);
            UpdateEmptyState();
            return;
        }

        RequestRows();
    }

    /// <summary>Clears the report rows, the codes and the selections; the loaded table is kept.</summary>
    public void Clear()
    {
        ++_rowsRequest;
        IsBusy = false;
        _run = null;
        _pairs = Array.Empty<MatchedElementPair>();
        _oneSidedRows = Array.Empty<ComparisonRow>();
        _hasRun = false;
        HasReport = false;
        _rowsNotice = null;

        _suppressCodeChange = true;
        try
        {
            Codes.Clear();
            SelectedCode = null;
        }
        finally
        {
            _suppressCodeChange = false;
        }

        ApplyParameterNames(Array.Empty<string>());
        ClearRows();
        _tableFilter?.ClearAllFilters();
        ResetAreaTotals();
        UpdateEmptyState();
        SetStatus(string.Empty, false);
        SetSelectionMessage(string.Empty, false);
    }

    /// <summary>Restores the table path from the plugin settings and reads the table.</summary>
    /// <param name="settings">The loaded plugin settings.</param>
    /// <exception cref="ArgumentNullException"><paramref name="settings" /> is <see langword="null" />.</exception>
    public void ApplySettings(AppSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var filePath = settings.ParameterTableFilePath?.Trim() ?? string.Empty;
        TableFilePath = filePath;

        if (filePath.Length == 0)
        {
            ++_tableLoadRequest;
            ++_rowsRequest;
            IsBusy = false;
            _requirementTable = null;
            _tableReadError = null;

            if (_hasRun)
            {
                RequestRows();
                return;
            }

            ApplyParameterNames(Array.Empty<string>());
            ClearRows();
            ResetAreaTotals();
            UpdateEmptyState();
            return;
        }

        // The read is in progress already; a second load would only overwrite its status.
        if (IsBusy) return;

        _ = LoadTableAsync(filePath);
    }

    /// <summary>Writes the table path into the plugin settings.</summary>
    /// <param name="settings">The plugin settings to update.</param>
    /// <exception cref="ArgumentNullException"><paramref name="settings" /> is <see langword="null" />.</exception>
    public void ApplyTo(AppSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        settings.ParameterTableFilePath = TableFilePath?.Trim() ?? string.Empty;
    }

    /// <summary>Remembers the rows selected in the table.</summary>
    /// <param name="rows">The rows currently selected in the parameters grid.</param>
    public void SetSelectedRows(IReadOnlyList<ParameterRowViewModel> rows)
    {
        _selectedRows = rows ?? Array.Empty<ParameterRowViewModel>();
    }

    /// <summary>Picks the classifier workbook and reads it right away.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void BrowseTable()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите таблицу по заполнению BIM-модели",
            Filter = "Таблица Excel (*.xlsx)|*.xlsx|Все файлы (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;

        TableFilePath = dialog.FileName;
        _ = LoadTableAsync(dialog.FileName);
    }

    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void SelectInOriginal() => Select(ComparisonModelSide.Original);

    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void SelectInNew() => Select(ComparisonModelSide.Modified);

    private bool CanRun() => !IsBusy;

    private bool CanSelect() => !IsBusy && AllRows.Count > 0;

    /// <summary>
    ///     Reads the workbook on a background thread and applies it on the UI thread. A failed read
    ///     leaves the tab without a table: the previous table's columns would describe another file.
    /// </summary>
    private async Task LoadTableAsync(string filePath)
    {
        var request = ++_tableLoadRequest;

        IsBusy = true;
        SetStatus("Чтение таблицы параметров…", false);

        ParameterRequirementTable? requirementTable = null;
        ClassifierTable? table = null;
        string? error = null;
        try
        {
            table = await Task.Run(() => new ClassifierTableReader().Read(filePath));
            requirementTable = new ParameterRequirementTable(table);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "ModelComparer: не удалось прочитать таблицу параметров «{FilePath}».",
                filePath);
            error = $"Не удалось прочитать таблицу параметров: {exception.Message}";
        }

        _dispatcher.InvokeIfNeeded(() =>
        {
            if (request != _tableLoadRequest) return;

            IsBusy = false;

            if (table is null || requirementTable is null)
            {
                _requirementTable = null;
                _tableReadError = error ?? "Не удалось прочитать таблицу параметров.";

                if (_hasRun)
                {
                    RequestRows();
                }
                else
                {
                    ++_rowsRequest;
                    ApplyParameterNames(Array.Empty<string>());
                    ClearRows();
                    ResetAreaTotals();
                    UpdateEmptyState();
                }

                SetStatus(_tableReadError, true);
                return;
            }

            _requirementTable = requirementTable;
            _tableReadError = null;
            SetStatus(
                $"Таблица параметров загружена: лист «{table.SheetName}», кодов: {requirementTable.Codes.Count}.",
                false);

            RebuildCodes();

            if (_hasRun && Codes.Count > 0)
                RequestRows();
            else
                UpdateEmptyState();
        });
    }

    /// <summary>
    ///     Builds the code picker from the matched pairs: the pairs whose code is equal in both
    ///     models, sorted by code, and the room item after them when the comparison has matched
    ///     rooms. The selected item is kept by its code or by the room kind when it is still there,
    ///     otherwise the first item is selected. The descriptions come from the loaded table.
    /// </summary>
    private void RebuildCodes()
    {
        var preservedCode = SelectedCode?.Code;
        var preservedRooms = SelectedCode?.IsRoomCategory == true;

        var matchedCodes = _pairs
            .Where(pair => pair.CodeMatched)
            .Select(pair => pair.Code);

        var oneSidedCodes = _oneSidedRows
            .Select(CodeOf)
            .Where(code => code.Length > 0);

        var codes = matchedCodes
            .Concat(oneSidedCodes)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToList();

        var hasRooms = _pairs.Any(pair => pair.Modified.IsRoom) || _oneSidedRows.Any(IsRoom);

        _suppressCodeChange = true;
        try
        {
            Codes.Clear();

            CodeOption? preserved = null;
            foreach (var code in codes)
            {
                var option = new CodeOption(code, _requirementTable?.DescriptionOf(code) ?? string.Empty);
                Codes.Add(option);

                if (preservedCode is not null && string.Equals(code, preservedCode, StringComparison.Ordinal))
                    preserved = option;
            }

            if (hasRooms)
            {
                var rooms = CodeOption.ForRooms();
                Codes.Add(rooms);
                if (preservedRooms) preserved = rooms;
            }

            SelectedCode = preserved ?? Codes.FirstOrDefault();
        }
        finally
        {
            _suppressCodeChange = false;
        }
    }

    /// <summary>
    ///     Rebuilds the rows of the selected item: the required parameters of the selected code, or of
    ///     the matched rooms. A code whose requirement the table lacks shows the empty state; the room
    ///     item keeps its rows and its area total without a table.
    /// </summary>
    private void RequestRows()
    {
        var request = ++_rowsRequest;
        _rowsNotice = null;
        IsBusy = false;
        ResetAreaTotals();

        var option = SelectedCode;
        if (option is null)
        {
            ApplyParameterNames(Array.Empty<string>());
            ClearRows();
            UpdateEmptyState();
            return;
        }

        if (option.IsRoomCategory)
            RequestRoomRows(request);
        else
            RequestCodeRows(request, option.Code);
    }

    /// <summary>
    ///     Reads the required parameters of one code — of the matched pairs of the code and of the
    ///     elements of the code that exist in one model only — and the areas of the room pairs among
    ///     its rows from both models on the Revit thread and fills the table. A superseded request is
    ///     dropped, so a quick code switch never shows the previous code's values.
    /// </summary>
    private void RequestCodeRows(int request, string code)
    {
        var parameterNames = _requirementTable?.RequiredParametersOf(code) ?? Array.Empty<string>();
        ApplyParameterNames(parameterNames);
        ClearRows();

        if (_requirementTable is null)
        {
            SetStatus($"Выберите таблицу параметров, чтобы увидеть обязательные параметры кода {code}.", false);
            UpdateEmptyState();
            return;
        }

        if (parameterNames.Count == 0)
        {
            SetStatus($"В таблице нет обязательных параметров для кода {code}.", false);
            UpdateEmptyState();
            return;
        }

        var codePairs = _pairs
            .Where(pair => pair.CodeMatched && string.Equals(pair.Code, code, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var codeOneSidedRows = _oneSidedRows
            .Where(row => string.Equals(CodeOf(row), code, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (_run is not { } run || (codePairs.Count == 0 && codeOneSidedRows.Count == 0))
        {
            _rowsNotice = $"Нет элементов с кодом {code}.";
            UpdateEmptyState();
            SetStatus(_rowsNotice, false);
            return;
        }

        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus(NoApplicationMessage, true);
            UpdateEmptyState();
            return;
        }

        IsBusy = true;
        _rowsNotice = $"Чтение параметров кода {code}…";
        UpdateEmptyState();
        SetStatus(_rowsNotice, false);

        _revit.Post(() =>
        {
            ParameterComparisonReport? comparison = null;
            AreaTotals? areaTotals = null;
            string? error = null;
            try
            {
                var originalValues = _parameterReader.Read(
                    uiApplication,
                    run.OriginalDocumentKey,
                    CollectIds(codePairs, ComparisonModelSide.Original, codeOneSidedRows),
                    parameterNames);

                var modifiedValues = _parameterReader.Read(
                    uiApplication,
                    run.ModifiedDocumentKey,
                    CollectIds(codePairs, ComparisonModelSide.Modified, codeOneSidedRows),
                    parameterNames);

                comparison = new RequiredParameterComparer()
                    .Compare(code, parameterNames, codePairs, codeOneSidedRows, originalValues, modifiedValues);

                areaTotals = ReadAreaTotals(uiApplication, run, codePairs);
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "ModelComparer: обязательные параметры кода {Code} не прочитаны.",
                    code);
                error = $"Не удалось прочитать параметры кода {code}: {exception.Message}";
            }

            _dispatcher.InvokeIfNeeded(() =>
            {
                if (request != _rowsRequest) return;

                IsBusy = false;

                if (comparison is null)
                {
                    ClearRows();
                    _rowsNotice = $"Не удалось прочитать параметры кода {code}.";
                    UpdateEmptyState();
                    SetStatus(error ?? "Не удалось прочитать параметры.", true);
                    return;
                }

                ApplyComparison(comparison, areaTotals);
            });
        });
    }

    /// <summary>
    ///     Reads the columns, the values and the room areas of the matched rooms and of the rooms that
    ///     exist in one model only from both models on the Revit thread and fills the table. Without
    ///     a table the rows keep the static columns and the area total: the room block of the classifier table
    ///     table is optional.
    /// </summary>
    private void RequestRoomRows(int request)
    {
        var roomPairs = _pairs.Where(pair => pair.Modified.IsRoom).ToList();
        var oneSidedRooms = _oneSidedRows.Where(IsRoom).ToList();
        if (roomPairs.Count == 0 && oneSidedRooms.Count == 0)
        {
            ApplyParameterNames(Array.Empty<string>());
            ClearRows();
            _rowsNotice = NoRoomsMessage;
            UpdateEmptyState();
            SetStatus(NoRoomsMessage, false);
            return;
        }

        var parameterNames = ResolveRoomParameterNames(roomPairs, oneSidedRooms);
        ApplyParameterNames(parameterNames);
        ClearRows();

        if (_run is not { } run)
        {
            UpdateEmptyState();
            return;
        }

        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus(NoApplicationMessage, true);
            UpdateEmptyState();
            return;
        }

        IsBusy = true;
        _rowsNotice = "Чтение параметров помещений…";
        UpdateEmptyState();
        SetStatus(_rowsNotice, false);

        _revit.Post(() =>
        {
            ParameterComparisonReport? comparison = null;
            AreaTotals? areaTotals = null;
            string? error = null;
            try
            {
                var originalValues = parameterNames.Count == 0
                    ? NoValues
                    : _parameterReader.Read(
                        uiApplication,
                        run.OriginalDocumentKey,
                        CollectIds(roomPairs, ComparisonModelSide.Original, oneSidedRooms),
                        parameterNames);

                var modifiedValues = parameterNames.Count == 0
                    ? NoValues
                    : _parameterReader.Read(
                        uiApplication,
                        run.ModifiedDocumentKey,
                        CollectIds(roomPairs, ComparisonModelSide.Modified, oneSidedRooms),
                        parameterNames);

                comparison = new RequiredParameterComparer()
                    .Compare(string.Empty, parameterNames, roomPairs, oneSidedRooms, originalValues, modifiedValues);

                areaTotals = ReadAreaTotals(uiApplication, run, roomPairs);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "ModelComparer: параметры помещений не прочитаны.");
                error = $"Не удалось прочитать параметры помещений: {exception.Message}";
            }

            _dispatcher.InvokeIfNeeded(() =>
            {
                if (request != _rowsRequest) return;

                IsBusy = false;

                if (comparison is null)
                {
                    ClearRows();
                    _rowsNotice = NoRoomsReadMessage;
                    UpdateEmptyState();
                    SetStatus(error ?? NoRoomsReadMessage, true);
                    return;
                }

                ApplyRoomComparison(comparison, areaTotals);
            });
        });
    }

    /// <summary>
    ///     The required parameters of the room rows: the union of the code-less rows of the classifier table
    ///     with the category of each matched room pair and of each room that exists in one model only,
    ///     in the order of the first appearance. Without a table the list is empty and the table keeps
    ///     only the static columns.
    /// </summary>
    private IReadOnlyList<string> ResolveRoomParameterNames(
        IReadOnlyList<MatchedElementPair> roomPairs,
        IReadOnlyList<ComparisonRow> oneSidedRooms)
    {
        var table = _requirementTable;
        if (table is null) return Array.Empty<string>();

        var parameters = new List<string>();
        var seenParameters = new HashSet<string>(StringComparer.Ordinal);
        var seenCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var pair in roomPairs)
            AddCategoryParameters(pair.Modified.CategoryName);

        foreach (var room in oneSidedRooms)
            AddCategoryParameters((room.Modified ?? room.Original)!.CategoryName);

        return parameters;

        void AddCategoryParameters(string categoryName)
        {
            if (!seenCategories.Add(categoryName)) return;

            foreach (var parameterName in table.RequiredParametersOfCategory(categoryName))
                if (seenParameters.Add(parameterName)) parameters.Add(parameterName);
        }
    }

    /// <summary>
    ///     The area totals of the room pairs among the table rows; <see langword="null" /> when the
    ///     rows have no rooms or no area was read. A failed area read leaves the total hidden instead
    ///     of failing the parameter read. Runs on the Revit thread.
    /// </summary>
    private AreaTotals? ReadAreaTotals(
        UIApplication uiApplication,
        ComparisonRunResult run,
        IReadOnlyList<MatchedElementPair> pairs)
    {
        var roomPairs = pairs.Where(pair => pair.Modified.IsRoom || pair.Original.IsRoom).ToList();
        if (roomPairs.Count == 0) return null;

        try
        {
            var originalAreas = _parameterReader.ReadRoomAreas(
                uiApplication,
                run.OriginalDocumentKey,
                CollectIds(roomPairs, ComparisonModelSide.Original));

            var modifiedAreas = _parameterReader.ReadRoomAreas(
                uiApplication,
                run.ModifiedDocumentKey,
                CollectIds(roomPairs, ComparisonModelSide.Modified));

            return AreaTotals.Sum(roomPairs, originalAreas, modifiedAreas);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "ModelComparer: площади помещений не прочитаны — итог по площади скрыт.");
            return null;
        }
    }

    private void ApplyComparison(ParameterComparisonReport comparison, AreaTotals? areaTotals)
    {
        ApplyRows(comparison, areaTotals);
        SetStatus(StatusWithLinksNote(FormatComparisonStatus($"Код {comparison.Code}", comparison)), false);
        SetSelectionMessage(string.Empty, false);
    }

    private void ApplyRoomComparison(ParameterComparisonReport comparison, AreaTotals? areaTotals)
    {
        ApplyRows(comparison, areaTotals);
        SetSelectionMessage(string.Empty, false);

        if (_requirementTable is null)
        {
            SetStatus(_tableReadError ?? RoomNoTableMessage, _tableReadError is not null);
            return;
        }

        if (comparison.ParameterNames.Count == 0)
        {
            SetStatus(RoomNoParametersMessage, false);
            return;
        }

        SetStatus(StatusWithLinksNote(FormatComparisonStatus("Помещения", comparison)), false);
    }

    /// <summary>
    ///     The status line of a code or of the room item: the row, change and one-sided counters; the
    ///     «различий нет» hint is added only when matched pairs were compared — one-sided elements
    ///     have no other model to compare with, so they never count as changed.
    /// </summary>
    private static string FormatComparisonStatus(string prefix, ParameterComparisonReport comparison)
    {
        var oneSided = comparison.OnlyInOriginalCount + comparison.OnlyInModifiedCount;
        var message = oneSided == 0
            ? $"{prefix}: элементов {comparison.Rows.Count}, с изменениями {comparison.RowsWithChanges}."
            : $"{prefix}: элементов {comparison.Rows.Count}, с изменениями {comparison.RowsWithChanges}; " +
              $"только в старой {comparison.OnlyInOriginalCount}, только в новой {comparison.OnlyInModifiedCount}.";

        if (comparison.RowsWithChanges == 0 && comparison.Rows.Count > oneSided)
            message += " Различий по обязательным параметрам нет.";

        return message;
    }

    private void ApplyRows(ParameterComparisonReport comparison, AreaTotals? areaTotals)
    {
        _rowsNotice = null;

        var rows = new List<ParameterRowViewModel>(comparison.Rows.Count);
        foreach (var row in comparison.Rows) rows.Add(new ParameterRowViewModel(row));
        AllRows.ReplaceAll(rows);

        ApplyAreaTotals(areaTotals);
        ClearSelection();
        UpdateEmptyState();
        NotifySelectionCanExecuteChanged();
    }

    /// <summary>
    ///     The area total line under the table: both sums in square metres with one decimal, the
    ///     signed difference and the number of the room pairs. Hidden when no area was read.
    /// </summary>
    private void ApplyAreaTotals(AreaTotals? totals)
    {
        AreaTotalsText = totals is { HasValues: true } value ? FormatAreaTotals(value) : string.Empty;
        HasAreaTotals = AreaTotalsText.Length > 0;
    }

    private static string FormatAreaTotals(AreaTotals totals)
    {
        var original = FormatSquareMeters(totals.OriginalSquareMeters);
        var modified = FormatSquareMeters(totals.ModifiedSquareMeters);
        var difference = FormatDifference(totals.DifferenceSquareMeters);
        return $"Итого площадь помещений: старая — {original} м², новая — {modified} м², разница {difference} м² (помещений: {totals.RoomCount})";
    }

    private static string FormatSquareMeters(double squareMeters) =>
        squareMeters.ToString("N1", CultureInfo.CurrentCulture);

    private static string FormatDifference(double squareMeters) =>
        squareMeters.ToString("+#,##0.0;-#,##0.0;0.0", CultureInfo.CurrentCulture);

    /// <summary>
    ///     The rows a selection command applies to: the selected ones, otherwise every row visible
    ///     under the column filters.
    /// </summary>
    private List<ParameterRowViewModel> GetActionRows() =>
        _selectedRows.Count > 0 ? _selectedRows.ToList() : Rows.Cast<ParameterRowViewModel>().ToList();

    private void Select(ComparisonModelSide side)
    {
        if (_run is not { } run)
        {
            SetSelectionMessage(NoRunMessage, true);
            return;
        }

        var rows = GetActionRows();
        var elementIds = rows
            .Select(row => side == ComparisonModelSide.Original ? row.OriginalElementId : row.ModifiedElementId)
            .Where(elementId => elementId > 0)
            .Distinct()
            .ToList();

        if (elementIds.Count == 0)
        {
            // The filters hide every row: the model has elements, the running selection has none to act on.
            var isHiddenByFilters = _selectedRows.Count == 0 && AllRows.Count > 0 && Rows.IsEmpty;
            SetSelectionMessage(
                isHiddenByFilters
                    ? NoVisibleRowsMessage
                    : side == ComparisonModelSide.Original ? NoOriginalElementsMessage : NoModifiedElementsMessage,
                true);
            return;
        }

        var targetDocumentKey = side == ComparisonModelSide.Original
            ? run.OriginalDocumentKey
            : run.ModifiedDocumentKey;
        SelectElements(targetDocumentKey, elementIds);
    }

    private void SelectElements(string targetDocumentKey, IReadOnlyList<long> elementIds)
    {
        if (elementIds.Count > ModelComparerConstants.MaxSelectInRevitCount)
        {
            SetSelectionMessage(
                $"Выделение ограничено {ModelComparerConstants.MaxSelectInRevitCount} элементами, отобрано {elementIds.Count}. Отметьте меньше строк или сузьте выбор фильтрами.",
                true);
            return;
        }

        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetSelectionMessage(NoApplicationMessage, true);
            return;
        }

        IsBusy = true;
        SetSelectionMessage("Выделение элементов в модели…", false);
        _revit.Post(() =>
        {
            SelectionOutcome outcome;
            try
            {
                outcome = _selectionService.Select(uiApplication, targetDocumentKey, elementIds);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "ModelComparer: не удалось выделить элементы в модели.");
                outcome = SelectionOutcome.Failed($"Не удалось выделить элементы: {exception.Message}");
            }

            _dispatcher.InvokeIfNeeded(() =>
            {
                IsBusy = false;
                SetSelectionMessage(outcome.Message, !outcome.Success);
            });
        });
    }

    /// <summary>
    ///     The document-local ids to read a side's parameter values for: the ids of the matched pairs
    ///     of that side plus the ids of the elements that exist in that model only.
    /// </summary>
    private static List<long> CollectIds(
        IReadOnlyList<MatchedElementPair> pairs,
        ComparisonModelSide side,
        IReadOnlyList<ComparisonRow>? oneSidedRows = null)
    {
        var elementIds = new List<long>(pairs.Count + (oneSidedRows?.Count ?? 0));
        foreach (var pair in pairs)
        {
            var elementId = side == ComparisonModelSide.Original
                ? pair.OriginalElementId
                : pair.ModifiedElementId;

            if (elementId > 0) elementIds.Add(elementId);
        }

        if (oneSidedRows is null) return elementIds;

        foreach (var row in oneSidedRows)
        {
            var elementId = side == ComparisonModelSide.Original
                ? row.OriginalElementId
                : row.ModifiedElementId;

            if (elementId is { } id && id > 0) elementIds.Add(id);
        }

        return elementIds;
    }

    /// <summary>The classification code of a reported element: the only existing side's code.</summary>
    private static string CodeOf(ComparisonRow row) =>
        row.ModifiedCode.Length > 0 ? row.ModifiedCode : row.OriginalCode;

    /// <summary>Whether the reported element is a room.</summary>
    private static bool IsRoom(ComparisonRow row) => (row.Modified ?? row.Original)!.IsRoom;

    private void ApplyParameterNames(IReadOnlyList<string> parameterNames) => ParameterNames = parameterNames;

    private void ClearRows()
    {
        AllRows.ReplaceAll(Array.Empty<ParameterRowViewModel>());
        ClearSelection();
        NotifySelectionCanExecuteChanged();
    }

    private void ClearSelection() => _selectedRows = Array.Empty<ParameterRowViewModel>();

    private void NotifySelectionCanExecuteChanged()
    {
        SelectInOriginalCommand.NotifyCanExecuteChanged();
        SelectInNewCommand.NotifyCanExecuteChanged();
    }

    private void ResetAreaTotals()
    {
        HasAreaTotals = false;
        AreaTotalsText = string.Empty;
    }

    /// <summary>
    ///     The rows the table shows and the hint over them: the empty state follows the filtered view,
    ///     so a filter that hides every row reads differently from a code that has no rows at all. The
    ///     notice of the current row request outranks the state-derived text.
    /// </summary>
    private void UpdateEmptyState()
    {
        IsEmpty = Rows.IsEmpty;
        EmptyMessage = _rowsNotice ?? (AllRows.Count == 0 ? ResolveEmptyMessage() : NoMatchesMessage);
    }

    /// <summary>
    ///     The hint over the empty table: why there is nothing to show. The state follows the run,
    ///     the picker items and the selected item, in that order.
    /// </summary>
    private string ResolveEmptyMessage()
    {
        if (!_hasRun) return NoRunMessage;
        if (Codes.Count == 0) return NoMatchedCodesMessage;

        var option = SelectedCode;
        if (option is null) return NoMatchedCodesMessage;
        if (option.IsRoomCategory) return NoRoomsMessage;
        if (_requirementTable is null) return NoTableMessage;

        if (ParameterNames.Count == 0)
            return $"В таблице нет обязательных параметров для кода {option.Code}.";

        return "Различий по обязательным параметрам нет.";
    }

    /// <summary>
    ///     Appends the links note to an informational status when the run included the elements of the
    ///     linked models: the tab shows only the pairs of the compared models themselves.
    /// </summary>
    private string StatusWithLinksNote(string message) =>
        _run is { IncludeLinkedElements: true } ? $"{message} {LinkedElementsNote}" : message;

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        IsError = isError;
    }

    private void SetSelectionMessage(string message, bool isError)
    {
        SelectionMessage = message;
        IsSelectionError = isError;
    }

    partial void OnSelectedCodeChanged(CodeOption? value)
    {
        if (_suppressCodeChange) return;

        RequestRows();
    }

    partial void OnParameterNamesChanged(IReadOnlyList<string> value) => ParameterColumnsChanged?.Invoke();

    partial void OnIsBusyChanged(bool value)
    {
        BrowseTableCommand.NotifyCanExecuteChanged();
        SelectInOriginalCommand.NotifyCanExecuteChanged();
        SelectInNewCommand.NotifyCanExecuteChanged();
    }
}
