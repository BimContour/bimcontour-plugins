using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.ElementArea.Localization;
using BimContour.Revit.ElementArea.Models;
using BimContour.Revit.ElementArea.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementArea.ViewModels;

/// <summary>
///     The «Площадь» tab: «Посчитать» collects the cladding elements (or the current model selection)
///     and computes the area of each one, «Записать площадь» writes the computed areas into the
///     instance parameter (creating and binding a missing project parameter first), the plaque above
///     the table shows the element count and the total area, «Скопировать в буфер» copies the summary
///     and the visible rows as TSV. The heavy work runs on the Revit thread through
///     <see cref="RevitTaskExecutor" />; the collection is replaced through the dispatcher.
/// </summary>
public sealed partial class AreaTabViewModel : StatusViewModelBase
{
    private readonly RevitTaskExecutor _revit;
    private readonly CladdingAreaService _service;
    private readonly ProgressWindowService _progress;
    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly ILogger<AreaTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private string? _documentKey;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private bool _onlySelected;
    [ObservableProperty] private string _parameterName = ElementAreaConstants.DefaultParameterName;
    [ObservableProperty] private bool _createProjectParameter = true;
    [ObservableProperty] private string _elementCountText = ElementAreaText.NoValueText;
    [ObservableProperty] private string _totalAreaText = ElementAreaText.NoValueText;

    /// <summary>Creates the tab.</summary>
    public AreaTabViewModel(
        RevitTaskExecutor revit,
        CladdingAreaService service,
        ProgressWindowService progress,
        JsonSettingsStore<AppSettings> settings,
        ILogger<AreaTabViewModel> logger)
    {
        _revit = revit;
        _service = service;
        _progress = progress;
        _settings = settings;
        _logger = logger;
    }

    /// <summary>Every row of the last calculation, before the column filters.</summary>
    public BulkObservableCollection<AreaRowViewModel> Rows { get; } = new();

    partial void OnIsBusyChanged(bool value)
    {
        CalculateCommand.NotifyCanExecuteChanged();
        WriteAreaCommand.NotifyCanExecuteChanged();
        CopyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    ///     Binds the tab to the UI application and restores the run settings (the selection switch, the
    ///     parameter name and the creation flag); called on every window open.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Attach(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;

        try
        {
            var settings = _settings.Load();
            OnlySelected = settings.OnlySelected;
            ParameterName = settings.ParameterName;
            CreateProjectParameter = settings.CreateProjectParameter;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "ElementArea: не удалось прочитать настройки.");
        }
    }

    /// <summary>
    ///     Clears the table, the plaque and the remembered document; called when the active document
    ///     changes — the element ids of the previous document mean nothing in the new one.
    /// </summary>
    public void Reset()
    {
        _documentKey = null;
        Rows.ReplaceAll(Array.Empty<AreaRowViewModel>());
        IsEmpty = true;
        ElementCountText = ElementAreaText.NoValueText;
        TotalAreaText = ElementAreaText.NoValueText;
        SetStatus(string.Empty, StatusMessageType.Info);
        CopyCommand.NotifyCanExecuteChanged();
        WriteAreaCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    ///     Collects the elements and computes their area on the Revit thread: the cladding filter of the
    ///     document, or exactly the current model selection when the switch is on. Read-only; the state
    ///     of the write parameter is resolved for every row.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCalculate))]
    private void Calculate()
    {
        if (_uiApplication is null) return;

        var uiApplication = _uiApplication;
        var onlySelected = OnlySelected;
        var runSettings = CurrentSettings();
        PersistPreferences();

        IsBusy = true;
        _progress.Show(ElementAreaText.CalculationProgressTitleText, uiApplication.MainWindowHandle);
        _revit.Post(() =>
        {
            try
            {
                var uiDocument = uiApplication.ActiveUIDocument;
                var document = uiDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(
                        ElementAreaText.NoDocumentText,
                        StatusMessageType.Error));
                    return;
                }

                IReadOnlyCollection<ElementId>? selection = null;
                if (onlySelected)
                {
                    selection = uiDocument!.Selection.GetElementIds().ToList();
                    if (selection.Count == 0)
                    {
                        _dispatcher.InvokeIfNeeded(() => SetStatus(
                            ElementAreaText.NoSelectionText,
                            StatusMessageType.Error));
                        return;
                    }
                }

                var calculation = _service.Calculate(document, selection, runSettings, _progress.Report);
                var documentKey = DocumentIdentity.Key(document);
                _dispatcher.InvokeIfNeeded(() =>
                {
                    _documentKey = documentKey;
                    ShowCalculation(calculation);
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "ElementArea: не удалось посчитать площадь.");
                _dispatcher.InvokeIfNeeded(() => SetStatus(
                    string.Format(CultureInfo.CurrentCulture, ElementAreaText.CalculationFailedText, exception.Message),
                    StatusMessageType.Error));
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private bool CanCalculate() => !IsBusy;

    /// <summary>
    ///     Writes the computed areas into the instance parameter on the Revit thread: the worksets are
    ///     checked out, a missing project parameter is created and bound to the categories of the
    ///     counted elements, and the values are written in one named transaction. The rows are
    ///     re-projected with their final statuses.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanWriteArea))]
    private void WriteArea()
    {
        if (_uiApplication is null || Rows.Count == 0) return;

        var uiApplication = _uiApplication;
        var runSettings = CurrentSettings();
        PersistPreferences();

        var rows = Rows.Select(row => row.Row).ToList();
        if (!rows.Any(row => row.NeedsWrite))
        {
            ShowNothingToWrite(rows);
            return;
        }

        var expectedKey = _documentKey;
        IsBusy = true;
        _progress.Show(ElementAreaText.WriteProgressTitleText, uiApplication.MainWindowHandle);
        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(
                        ElementAreaText.OpenDocumentToWriteText,
                        StatusMessageType.Error));
                    return;
                }

                // Id локальны для документа: запись строк другого документа попала бы в одноимённые
                // элементы, не имеющие отношения к расчёту.
                if (expectedKey is null
                    || !string.Equals(expectedKey, DocumentIdentity.Key(document), StringComparison.Ordinal))
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(
                        ElementAreaText.DifferentDocumentText,
                        StatusMessageType.Error));
                    return;
                }

                var result = _service.Write(document, runSettings, rows, _progress.Report);
                _dispatcher.InvokeIfNeeded(() => ShowWriteResult(rows, result, runSettings.EffectiveParameterName));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "ElementArea: не удалось записать площадь.");
                _dispatcher.InvokeIfNeeded(() => SetStatus(
                    string.Format(CultureInfo.CurrentCulture, ElementAreaText.WriteFailedText, exception.Message),
                    StatusMessageType.Error));
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private bool CanWriteArea() => !IsBusy && Rows.Count > 0;

    /// <summary>
    ///     Copies the summary and the visible (filtered and sorted) table rows to the clipboard as TSV,
    ///     so the report can be pasted into a spreadsheet.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCopy))]
    private void Copy()
    {
        try
        {
            Clipboard.SetText(BuildClipboardText());
            SetStatus(ElementAreaText.CopiedText, StatusMessageType.Info);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "ElementArea: не удалось скопировать таблицу в буфер обмена.");
            SetStatus(
                string.Format(CultureInfo.CurrentCulture, ElementAreaText.CopyFailedText, exception.Message),
                StatusMessageType.Error);
        }
    }

    private bool CanCopy() => !IsBusy && Rows.Count > 0;

    /// <summary>Replaces the table rows with the projection of the calculation result.</summary>
    private void ShowCalculation(AreaCalculation calculation)
    {
        ReplaceRows(calculation.Rows);
        ElementCountText = calculation.Rows.Count.ToString(CultureInfo.CurrentCulture);
        TotalAreaText = AreaFormat.Value(calculation.TotalAreaSquareMeters);

        SetStatus(
            FormatCalculationSummary(calculation),
            calculation.Rows.Count == 0 ? StatusMessageType.Error : StatusMessageType.Info);
    }

    /// <summary>Replaces the table rows with the projection of the written rows and reports the outcome.</summary>
    private void ShowWriteResult(IReadOnlyList<AreaRow> rows, AreaWriteResult result, string parameterName)
    {
        ReplaceRows(rows);

        if (!result.IsSuccess)
        {
            SetStatus(ElementAreaText.DescribeIssue(result.Issue, parameterName, result.Detail), StatusMessageType.Error);
            return;
        }

        if (!string.IsNullOrWhiteSpace(result.Detail))
        {
            SetStatus(
                string.Format(CultureInfo.CurrentCulture, ElementAreaText.WriteFailedText, result.Detail),
                StatusMessageType.Error);
            return;
        }

        SetStatus(
            FormatWriteSummary(rows),
            HasWriteProblems(rows) ? StatusMessageType.Error : StatusMessageType.Info);
    }

    /// <summary>The status when the user pressed «Записать площадь» but nothing needs a write.</summary>
    private void ShowNothingToWrite(IReadOnlyList<AreaRow> rows)
    {
        if (rows.Any(row => row.Status == AreaRowStatus.NoParameter))
        {
            SetStatus(ElementAreaText.NoParameterWriteHintText, StatusMessageType.Error);
            return;
        }

        if (HasWriteProblems(rows))
        {
            SetStatus(FormatWriteSummary(rows), StatusMessageType.Error);
            return;
        }

        SetStatus(ElementAreaText.NothingToWriteText, StatusMessageType.Info);
    }

    /// <summary>Replaces the rows with a new projection, keeping the table state notifications in one batch.</summary>
    private void ReplaceRows(IReadOnlyList<AreaRow> rows)
    {
        Rows.ReplaceAll(rows.Select(row => new AreaRowViewModel(row)));
        IsEmpty = Rows.Count == 0;
        CopyCommand.NotifyCanExecuteChanged();
        WriteAreaCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The current run settings built on the UI thread.</summary>
    private AreaSettings CurrentSettings() => new(ParameterName, CreateProjectParameter);

    /// <summary>
    ///     The status after the calculation: the element count and the total area, the rows to write,
    ///     the elements without area, the parameter problems, and whether the run counted the selection.
    /// </summary>
    private string FormatCalculationSummary(AreaCalculation calculation)
    {
        if (calculation.Rows.Count == 0)
            return calculation.SelectionOnly
                ? ElementAreaText.SelectedElementsNotFoundText
                : ElementAreaText.NoCladdingElementsText;

        var message = string.Format(
            CultureInfo.CurrentCulture,
            ElementAreaText.CalculatedSummaryFormatText,
            calculation.Rows.Count,
            AreaFormat.Value(calculation.TotalAreaSquareMeters));

        message += string.Format(
            CultureInfo.CurrentCulture,
            ElementAreaText.ToWriteSuffixFormatText,
            calculation.Rows.Count(row => row.NeedsWrite));
        message = AppendCount(message, ElementAreaText.NoAreaSuffixFormatText, calculation.Rows.Count(row => row.Status == AreaRowStatus.NoArea));
        message = AppendCount(message, ElementAreaText.NoParameterSuffixFormatText, calculation.Rows.Count(row => row.Status == AreaRowStatus.NoParameter));
        message = AppendCount(message, ElementAreaText.ReadOnlySuffixFormatText, calculation.Rows.Count(row => row.Status == AreaRowStatus.ReadOnly));
        message = AppendCount(message, ElementAreaText.WrongTypeSuffixFormatText, calculation.Rows.Count(row => row.Status == AreaRowStatus.WrongParameterType));

        if (calculation.Rows.Any(row => row.Status == AreaRowStatus.NoParameter) && !CreateProjectParameter)
            message += " " + ElementAreaText.CreateParameterHintText;

        if (calculation.SelectionOnly) message += ElementAreaText.SelectionSuffixText;

        return message + ".";
    }

    /// <summary>
    ///     The status after the write: written, unchanged and errors, plus the skip counts that have
    ///     their own reason.
    /// </summary>
    private static string FormatWriteSummary(IReadOnlyList<AreaRow> rows)
    {
        var message = string.Format(
            CultureInfo.CurrentCulture,
            ElementAreaText.WrittenSummaryFormatText,
            rows.Count(row => row.Status == AreaRowStatus.Written),
            rows.Count(row => row.Status == AreaRowStatus.Unchanged),
            rows.Count(row => row.Status == AreaRowStatus.WriteError));

        message = AppendCount(message, ElementAreaText.NoAreaSuffixFormatText, rows.Count(row => row.Status == AreaRowStatus.NoArea));
        message = AppendCount(message, ElementAreaText.NoParameterSuffixFormatText, rows.Count(row => row.Status == AreaRowStatus.NoParameter));
        message = AppendCount(message, ElementAreaText.ReadOnlySuffixFormatText, rows.Count(row => row.Status == AreaRowStatus.ReadOnly));
        message = AppendCount(message, ElementAreaText.WrongTypeSuffixFormatText, rows.Count(row => row.Status == AreaRowStatus.WrongParameterType));
        message = AppendCount(message, ElementAreaText.WorksetSuffixFormatText, rows.Count(row => row.Status == AreaRowStatus.WorksetNotEditable));

        return message + ".";
    }

    /// <summary>Whether the write left rows that were not written because of a problem.</summary>
    private static bool HasWriteProblems(IReadOnlyList<AreaRow> rows) => rows.Any(row =>
        row.Status is AreaRowStatus.WriteError
            or AreaRowStatus.WorksetNotEditable
            or AreaRowStatus.NoParameter
            or AreaRowStatus.ReadOnly
            or AreaRowStatus.WrongParameterType);

    private static string AppendCount(string message, string format, int count)
        => count > 0 ? message + string.Format(CultureInfo.CurrentCulture, format, count) : message;

    /// <summary>The copied report: the summary line, the header and the visible rows as TSV.</summary>
    private string BuildClipboardText()
    {
        var visibleRows = VisibleRows();

        var builder = new StringBuilder();
        builder.AppendFormat(
            CultureInfo.CurrentCulture,
            ElementAreaText.CopySummaryFormatText,
            visibleRows.Count,
            TotalAreaText);
        builder.AppendLine();
        builder.AppendLine(string.Join(
            "\t",
            ElementAreaText.ColumnIdText,
            ElementAreaText.ColumnLevelText,
            ElementAreaText.ColumnAreaText,
            ElementAreaText.ColumnStatusText));

        foreach (var row in visibleRows)
            builder.AppendLine(string.Join("\t", row.ElementIdText, row.LevelName, row.AreaText, row.StatusText));

        return builder.ToString();
    }

    /// <summary>
    ///     The rows the table currently shows: the default collection view carries the column filters
    ///     and the header sort, so the copy matches what the user sees.
    /// </summary>
    private IReadOnlyList<AreaRowViewModel> VisibleRows()
    {
        var view = CollectionViewSource.GetDefaultView(Rows);
        if (view is null) return Rows.ToList();

        var rows = new List<AreaRowViewModel>(Rows.Count);
        foreach (var item in view)
        {
            if (item is AreaRowViewModel row) rows.Add(row);
        }

        return rows;
    }

    /// <summary>Persists the run settings so the next open restores them; best-effort.</summary>
    private void PersistPreferences()
    {
        try
        {
            var settings = _settings.Load();
            settings.OnlySelected = OnlySelected;
            settings.ParameterName = ParameterName;
            settings.CreateProjectParameter = CreateProjectParameter;
            _settings.Save(settings);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "ElementArea: не удалось сохранить настройки.");
        }
    }
}
