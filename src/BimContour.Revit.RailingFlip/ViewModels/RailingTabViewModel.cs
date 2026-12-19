using System.Globalization;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.RailingFlip.Localization;
using BimContour.Revit.RailingFlip.Models;
using BimContour.Revit.RailingFlip.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.RailingFlip.ViewModels;

/// <summary>
///     The «Ограждения» tab: «Взять выделение» reads the current model selection and fills the table
///     with its railings; «Перевернуть траекторию на 180°» reverses the trajectory sketch line of
///     every railing in the table in one transaction. The work runs on the Revit thread through
///     <see cref="RevitTaskExecutor" />; rows are replaced through the dispatcher.
/// </summary>
public sealed partial class RailingTabViewModel : StatusViewModelBase
{
    private readonly RevitTaskExecutor _revit;
    private readonly RailingFlipService _service;
    private readonly ILogger<RailingTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private string? _documentKey;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isEmpty = true;

    /// <summary>Creates the tab.</summary>
    public RailingTabViewModel(
        RevitTaskExecutor revit,
        RailingFlipService service,
        ILogger<RailingTabViewModel> logger)
    {
        _revit = revit;
        _service = service;
        _logger = logger;
    }

    /// <summary>Every railing captured from the last selection read, before the column filters.</summary>
    public BulkObservableCollection<RailingRowViewModel> Rows { get; } = new();

    partial void OnIsBusyChanged(bool value)
    {
        ReadSelectionCommand.NotifyCanExecuteChanged();
        FlipCommand.NotifyCanExecuteChanged();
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
                ShowSelectionError(RailingFlipText.NoDocumentText);
                return;
            }

            var selection = _service.ReadSelection(document, uiDocument!.Selection.GetElementIds());
            ShowSelection(selection);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "RailingFlip: не удалось прочитать выделение.");
            ShowSelectionError(string.Format(
                CultureInfo.CurrentCulture,
                RailingFlipText.SelectionFailedFormatText,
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
                    ReplaceRows(Array.Empty<RailingRow>());
                    _documentKey = null;
                    SetStatus(RailingFlipText.DocumentChangedText, StatusMessageType.Info);
                });
            }
            catch (Exception exception)
            {
                // Документ может закрываться: в WPF-обработчике исключение недопустимо.
                _logger.LogWarning(exception, "RailingFlip: не удалось проверить активный документ при активации окна.");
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
                    _dispatcher.InvokeIfNeeded(() => ShowSelectionError(RailingFlipText.NoDocumentText));
                    return;
                }

                var selection = _service.ReadSelection(document, uiDocument!.Selection.GetElementIds());
                _dispatcher.InvokeIfNeeded(() => ShowSelection(selection));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "RailingFlip: не удалось прочитать выделение.");
                _dispatcher.InvokeIfNeeded(() => ShowSelectionError(string.Format(
                    CultureInfo.CurrentCulture,
                    RailingFlipText.SelectionFailedFormatText,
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
    ///     Turns every railing in the table on the Revit thread: worksets are checked out first, then
    ///     one named transaction reverses the trajectory path (sketch line) of each railing. The rows
    ///     are updated in place and re-projected with their final statuses.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanFlip))]
    private void Flip()
    {
        if (_uiApplication is null || Rows.Count == 0) return;

        var uiApplication = _uiApplication;
        var rows = Rows.Select(item => item.Row).ToList();
        var expectedKey = _documentKey;

        IsBusy = true;
        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(RailingFlipText.NoDocumentText, StatusMessageType.Error));
                    return;
                }

                // Id локальны для документа: разворот строк другого документа задел бы одноимённые
                // элементы, не имеющие отношения к выделению.
                if (expectedKey is null
                    || !string.Equals(expectedKey, DocumentIdentity.Key(document), StringComparison.Ordinal))
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(RailingFlipText.DifferentDocumentText, StatusMessageType.Error));
                    return;
                }

                var result = _service.ReverseTrajectories(document, rows);
                _dispatcher.InvokeIfNeeded(() => ShowFlipResult(rows, result));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "RailingFlip: не удалось развернуть траектории ограждений.");
                _dispatcher.InvokeIfNeeded(() => SetStatus(
                    string.Format(CultureInfo.CurrentCulture, RailingFlipText.FlipFailedFormatText, exception.Message),
                    StatusMessageType.Error));
            }
            finally
            {
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private bool CanFlip() => !IsBusy && Rows.Count > 0;

    /// <summary>Shows the captured selection: the rows, the document key and the selection summary.</summary>
    private void ShowSelection(RailingSelection selection)
    {
        _documentKey = selection.DocumentKey;
        ReplaceRows(selection.Rows);
        SetStatus(
            RailingFlipText.DescribeSelection(selection),
            selection.Rows.Count == 0 ? StatusMessageType.Error : StatusMessageType.Info);
    }

    /// <summary>Clears the table and reports a selection-read problem.</summary>
    private void ShowSelectionError(string message)
    {
        ReplaceRows(Array.Empty<RailingRow>());
        _documentKey = null;
        SetStatus(message, StatusMessageType.Error);
    }

    /// <summary>Shows the per-row outcome of a turn run and reports its summary.</summary>
    private void ShowFlipResult(IReadOnlyList<RailingRow> rows, RailingFlipResult result)
    {
        ReplaceRows(rows);

        switch (result.Issue)
        {
            case RailingFlipIssue.ReadOnlyDocument:
                SetStatus(RailingFlipText.ReadOnlyDocumentText, StatusMessageType.Error);
                return;

            case RailingFlipIssue.TransactionFailed:
                SetStatus(
                    string.IsNullOrWhiteSpace(result.Detail)
                        ? RailingFlipText.TransactionRolledBackText
                        : string.Format(CultureInfo.CurrentCulture, RailingFlipText.FlipFailedFormatText, result.Detail),
                    StatusMessageType.Error);
                return;
        }

        var done = rows.Count(row => row.Status == RailingRowStatus.Done);
        var errors = rows.Count(row => row.Status == RailingRowStatus.Error);
        var worksets = rows.Count(row => row.Status == RailingRowStatus.WorksetNotEditable);
        var notFound = rows.Count(row => row.Status == RailingRowStatus.NotFound);

        var message = string.Format(CultureInfo.CurrentCulture, RailingFlipText.FlipSummaryFormatText, done, rows.Count);
        if (errors > 0) message += string.Format(CultureInfo.CurrentCulture, RailingFlipText.ErrorSuffixFormatText, errors);
        if (worksets > 0) message += string.Format(CultureInfo.CurrentCulture, RailingFlipText.WorksetSuffixFormatText, worksets);
        if (notFound > 0) message += string.Format(CultureInfo.CurrentCulture, RailingFlipText.NotFoundSuffixFormatText, notFound);

        var firstDetail = rows
            .Where(row => !string.IsNullOrWhiteSpace(row.Detail))
            .Select(row => row.Detail.Trim())
            .FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(firstDetail))
            message += string.Format(CultureInfo.CurrentCulture, RailingFlipText.FirstErrorFormatText, firstDetail);

        SetStatus(
            message,
            done == rows.Count ? StatusMessageType.Info : StatusMessageType.Error);
    }

    /// <summary>Replaces the table rows with a new projection, keeping the table notifications in one batch.</summary>
    private void ReplaceRows(IReadOnlyList<RailingRow> rows)
    {
        Rows.ReplaceAll(rows.Select(row => new RailingRowViewModel(row)));
        IsEmpty = Rows.Count == 0;
        FlipCommand.NotifyCanExecuteChanged();
    }
}
