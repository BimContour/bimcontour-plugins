using System.Globalization;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.PanelToWall.Localization;
using BimContour.Revit.PanelToWall.Models;
using BimContour.Revit.PanelToWall.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.PanelToWall.ViewModels;

/// <summary>
///     The «Витражи» tab: «Взять выделение» reads the current model selection and fills the table
///     with its curtain walls; «Заменить нижний ряд стенами» removes the bottom row of every ready
///     curtain wall and builds walls in its place, each curtain wall in its own transaction. The work
///     runs on the Revit thread through <see cref="RevitTaskExecutor" />; rows are replaced through
///     the dispatcher.
/// </summary>
public sealed partial class PanelToWallTabViewModel : StatusViewModelBase
{
    private readonly RevitTaskExecutor _revit;
    private readonly PanelToWallService _service;
    private readonly ProgressWindowService _progress;
    private readonly ResultsTabViewModel _results;
    private readonly ILogger<PanelToWallTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private string? _documentKey;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isEmpty = true;

    /// <summary>Creates the tab.</summary>
    public PanelToWallTabViewModel(
        RevitTaskExecutor revit,
        PanelToWallService service,
        ProgressWindowService progress,
        ResultsTabViewModel results,
        ILogger<PanelToWallTabViewModel> logger)
    {
        _revit = revit;
        _service = service;
        _progress = progress;
        _results = results;
        _logger = logger;
    }

    /// <summary>Every curtain wall captured from the last selection read, before the column filters.</summary>
    public BulkObservableCollection<PanelToWallRowViewModel> Rows { get; } = new();

    partial void OnIsBusyChanged(bool value)
    {
        ReadSelectionCommand.NotifyCanExecuteChanged();
        RunCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    ///     Binds the tab to the UI application; called on every window open, on the Revit thread.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    /// <summary>
    ///     Reads the current model selection synchronously on the Revit thread and fills the table.
    ///     Called by the window initialization: the ribbon command already runs in the Revit API
    ///     context, so no external event is needed for the first read.
    /// </summary>
    public void CaptureSelection()
    {
        if (_uiApplication is null) return;

        try
        {
            var uiDocument = _uiApplication.ActiveUIDocument;
            var document = uiDocument?.Document;
            if (document is null)
            {
                ShowSelectionError(PanelToWallText.NoDocumentText);
                return;
            }

            var selectedIds = uiDocument!.Selection.GetElementIds();
            if (selectedIds.Count == 0)
            {
                ShowSelection(_service.ReadSelection(document, selectedIds));
                return;
            }

            // Синхронное чтение и планирование блокируют Revit-поток: прогресс-окно на отдельном
            // STA-потоке показывает, что Revit работает, а не завис.
            _progress.Show(PanelToWallText.ReadProgressTitleText, _uiApplication.MainWindowHandle);
            try
            {
                var selection = _service.ReadSelection(document, selectedIds, ReportProgress);
                ShowSelection(selection);
            }
            finally
            {
                _progress.Close();
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "PanelToWall: не удалось прочитать выделение.");
            ShowSelectionError(string.Format(
                CultureInfo.CurrentCulture,
                PanelToWallText.SelectionFailedFormatText,
                exception.Message));
        }
    }

    /// <summary>
    ///     Called by the window on every activation: the window is modeless, so the user may have
    ///     switched documents while it stayed open. The document is read on the Revit thread — a
    ///     <see cref="UIApplication" /> wrapper captured in the command context must not be
    ///     dereferenced from a WPF event handler.
    /// </summary>
    public void OnWindowActivated()
    {
        var uiApplication = _uiApplication;
        if (uiApplication is null || IsBusy || Rows.Count == 0) return;

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null) return;
                if (string.Equals(DocumentIdentity.Key(document), _documentKey, StringComparison.Ordinal)) return;

                _dispatcher.InvokeIfNeeded(() =>
                {
                    ReplaceRows(Array.Empty<PanelToWallRow>());
                    _results.Clear();
                    _documentKey = null;
                    SetStatus(PanelToWallText.DocumentChangedText, StatusMessageType.Info);
                });
            }
            catch (Exception exception)
            {
                // Документ может закрываться: в WPF-обработчике исключение недопустимо.
                _logger.LogWarning(exception, "PanelToWall: не удалось проверить активный документ при активации окна.");
            }
        });
    }

    /// <summary>Reads the current model selection on the Revit thread and replaces the table.</summary>
    [RelayCommand(CanExecute = nameof(CanReadSelection))]
    private void ReadSelection()
    {
        if (_uiApplication is null) return;

        var uiApplication = _uiApplication;
        IsBusy = true;
        _revit.Post(() =>
        {
            try
            {
                var uiDocument = uiApplication.ActiveUIDocument;
                var document = uiDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => ShowSelectionError(PanelToWallText.NoDocumentText));
                    return;
                }

                var selectedIds = uiDocument!.Selection.GetElementIds();
                if (selectedIds.Count == 0)
                {
                    var emptySelection = _service.ReadSelection(document, selectedIds);
                    _dispatcher.InvokeIfNeeded(() => ShowSelection(emptySelection));
                    return;
                }

                _progress.Show(PanelToWallText.ReadProgressTitleText, uiApplication.MainWindowHandle);
                try
                {
                    var selection = _service.ReadSelection(document, selectedIds, ReportProgress);
                    _dispatcher.InvokeIfNeeded(() => ShowSelection(selection));
                }
                finally
                {
                    _progress.Close();
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "PanelToWall: не удалось прочитать выделение.");
                _dispatcher.InvokeIfNeeded(() => ShowSelectionError(string.Format(
                    CultureInfo.CurrentCulture,
                    PanelToWallText.SelectionFailedFormatText,
                    exception.Message)));
            }
            finally
            {
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private bool CanReadSelection() => !IsBusy;

    /// <summary>
    ///     Replaces the bottom row of every ready curtain wall in the table on the Revit thread. Each
    ///     curtain wall is validated again and committed in its own transaction; rows are updated in
    ///     place and re-projected with their final statuses.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Run()
    {
        if (_uiApplication is null || Rows.Count == 0) return;

        var uiApplication = _uiApplication;
        var rows = Rows.Select(item => item.Row).ToList();
        var expectedKey = _documentKey;
        var attempted = rows.Count(row => row.Status == PanelToWallRowStatus.Ready);

        IsBusy = true;
        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(PanelToWallText.NoDocumentText, StatusMessageType.Error));
                    return;
                }

                // Id локальны для документа: строки другого документа задели бы одноимённые элементы,
                // не имеющие отношения к выделению.
                if (expectedKey is null
                    || !string.Equals(expectedKey, DocumentIdentity.Key(document), StringComparison.Ordinal))
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(PanelToWallText.DifferentDocumentText, StatusMessageType.Error));
                    return;
                }

                PanelToWallResult result;
                _progress.Show(PanelToWallText.RunProgressTitleText, uiApplication.MainWindowHandle);
                try
                {
                    result = _service.Execute(document, rows, ReportProgress);
                }
                finally
                {
                    _progress.Close();
                }

                _dispatcher.InvokeIfNeeded(() => ShowRunResult(rows, result, attempted));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "PanelToWall: не удалось выполнить замену нижнего ряда.");
                _dispatcher.InvokeIfNeeded(() => SetStatus(
                    string.Format(CultureInfo.CurrentCulture, PanelToWallText.RunFailedFormatText, exception.Message),
                    StatusMessageType.Error));
            }
            finally
            {
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private bool CanRun() => !IsBusy && Rows.Any(item => item.Row.Status == PanelToWallRowStatus.Ready);

    private void ReportProgress(string message, int processed, int total) => _progress.Report(message, processed, total);

    /// <summary>Shows the captured selection: the rows, the document key and the selection summary.</summary>
    private void ShowSelection(PanelToWallSelection selection)
    {
        var documentChanged = _documentKey is not null
                              && !string.Equals(_documentKey, selection.DocumentKey, StringComparison.Ordinal);
        _documentKey = selection.DocumentKey;
        if (documentChanged) _results.Clear();
        ReplaceRows(selection.Rows);
        SetStatus(
            PanelToWallText.DescribeSelection(selection),
            selection.Rows.Count == 0 ? StatusMessageType.Error : StatusMessageType.Info);
    }

    /// <summary>Clears the table and reports a selection-read problem.</summary>
    private void ShowSelectionError(string message)
    {
        ReplaceRows(Array.Empty<PanelToWallRow>());
        _documentKey = null;
        SetStatus(message, StatusMessageType.Error);
    }

    /// <summary>Shows the per-row outcome of a run and reports its summary.</summary>
    private void ShowRunResult(IReadOnlyList<PanelToWallRow> rows, PanelToWallResult result, int attempted)
    {
        ReplaceRows(rows);

        if (result.Issue == PanelToWallIssue.ReadOnlyDocument)
        {
            SetStatus(PanelToWallText.ReadOnlyDocumentText, StatusMessageType.Error);
            return;
        }

        _results.Show(rows);

        var done = rows.Count(row => row.Status == PanelToWallRowStatus.Done);
        var errors = rows.Count(row => row.Status == PanelToWallRowStatus.Error);
        var worksets = rows.Count(row => row.Status == PanelToWallRowStatus.WorksetNotEditable);
        var notFound = rows.Count(row => row.Status == PanelToWallRowStatus.NotFound);

        var message = string.Format(CultureInfo.CurrentCulture, PanelToWallText.RunSummaryFormatText, done, attempted);
        if (errors > 0) message += string.Format(CultureInfo.CurrentCulture, PanelToWallText.ErrorSuffixFormatText, errors);
        if (worksets > 0) message += string.Format(CultureInfo.CurrentCulture, PanelToWallText.WorksetSuffixFormatText, worksets);
        if (notFound > 0) message += string.Format(CultureInfo.CurrentCulture, PanelToWallText.NotFoundSuffixFormatText, notFound);

        var firstDetail = rows
            .Where(row => row.Status is PanelToWallRowStatus.Error or PanelToWallRowStatus.WorksetNotEditable
                && !string.IsNullOrWhiteSpace(row.Detail))
            .Select(row => row.Detail.Trim())
            .FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(firstDetail))
            message += string.Format(CultureInfo.CurrentCulture, PanelToWallText.FirstErrorFormatText, firstDetail);

        SetStatus(message, done == attempted ? StatusMessageType.Info : StatusMessageType.Error);
    }

    /// <summary>Replaces the table rows with a new projection, keeping the table notifications in one batch.</summary>
    private void ReplaceRows(IReadOnlyList<PanelToWallRow> rows)
    {
        Rows.ReplaceAll(rows.Select(row => new PanelToWallRowViewModel(row)));
        IsEmpty = Rows.Count == 0;
        RunCommand.NotifyCanExecuteChanged();
    }
}
