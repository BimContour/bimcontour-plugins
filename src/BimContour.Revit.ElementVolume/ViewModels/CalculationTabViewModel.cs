using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.ElementVolume.Core.Settings;
using BimContour.Revit.ElementVolume.Core.Volume;
using BimContour.Revit.ElementVolume.Localization;
using BimContour.Revit.ElementVolume.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementVolume.ViewModels;

/// <summary>
///     Represents the «Расчёт» tab: «Рассчитать» collects the elements of the checked categories and
///     builds the volume table, «Записать» writes the computed volumes into the parameter in one
///     named transaction. The heavy work runs on the Revit thread through
///     <see cref="RevitTaskExecutor" />; the collection is replaced through the dispatcher.
/// </summary>
public sealed partial class CalculationTabViewModel : StatusViewModelBase
{
    private readonly RevitTaskExecutor _revit;
    private readonly ElementVolumeService _service;
    private readonly SettingsTabViewModel _settings;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<CalculationTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private string? _documentKey;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isEmpty = true;

    /// <summary>Creates the tab.</summary>
    public CalculationTabViewModel(
        RevitTaskExecutor revit,
        ElementVolumeService service,
        SettingsTabViewModel settings,
        ProgressWindowService progress,
        ILogger<CalculationTabViewModel> logger)
    {
        _revit = revit;
        _service = service;
        _settings = settings;
        _progress = progress;
        _logger = logger;
    }

    /// <summary>Every row of the last calculation, before the column filters.</summary>
    public BulkObservableCollection<VolumeRowViewModel> Rows { get; } = new();

    partial void OnIsBusyChanged(bool value)
    {
        CalculateCommand.NotifyCanExecuteChanged();
        WriteCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Keeps the UI application the commands run against; called on every window open.</summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    /// <summary>
    ///     Clears the table; called when the active document changes — the element ids of the previous
    ///     document mean nothing in the new one.
    /// </summary>
    public void Reset()
    {
        _documentKey = null;
        Rows.ReplaceAll(Array.Empty<VolumeRowViewModel>());
        IsEmpty = true;
        SetStatus(string.Empty, StatusMessageType.Info);
        WriteCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    ///     Builds the table from the model: the volume of every instance of the checked categories and
    ///     the current state of the parameter. Read-only; runs on the Revit thread.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCalculate))]
    private void Calculate()
    {
        if (_uiApplication is null) return;

        var validation = _settings.Validate();
        if (validation is not null)
        {
            SetStatus(validation, StatusMessageType.Error);
            return;
        }

        var categoryIds = _settings.SelectedCategoryIds;
        if (categoryIds.Count == 0)
        {
            SetStatus(ElementVolumeText.NoCategoriesSelectedText, StatusMessageType.Error);
            return;
        }

        var settings = _settings.ToSettings();
        _settings.PersistBeforeRun();

        var uiApplication = _uiApplication;
        IsBusy = true;
        _progress.Show(ElementVolumeText.CalculationProgressTitleText, uiApplication.MainWindowHandle);
        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(
                        ElementVolumeText.OpenDocumentToCalculateText,
                        StatusMessageType.Error));
                    return;
                }

                var rows = _service.Calculate(document, categoryIds, settings, _progress.Report);
                _dispatcher.InvokeIfNeeded(() =>
                {
                    _documentKey = DocumentIdentity.Key(document);
                    ShowRows(rows);
                    SetStatus(
                        FormatCalculationSummary(rows, settings),
                        HasCalculationProblems(rows) ? StatusMessageType.Error : StatusMessageType.Info);
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "ElementVolume: не удалось рассчитать объём.");
                _dispatcher.InvokeIfNeeded(() => SetStatus(
                    string.Format(CultureInfo.InvariantCulture, ElementVolumeText.CalculationFailedText, exception.Message),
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
    ///     Writes the calculated volumes into the parameter on the Revit thread: one named transaction,
    ///     the parameter created and bound first when it is missing. The rows are updated in place and
    ///     re-projected into the table.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private void Write()
    {
        if (_uiApplication is null || Rows.Count == 0) return;

        var rows = Rows.Select(row => row.Row).ToList();
        if (!rows.Any(row => row.NeedsWrite))
        {
            if (rows.Any(row => row.Status == VolumeStatus.NoParameter))
            {
                SetStatus(ElementVolumeText.NoParameterWriteHintText, StatusMessageType.Error);
            }
            else if (HasWriteProblems(rows))
            {
                SetStatus(FormatWriteSummary(rows), StatusMessageType.Error);
            }
            else
            {
                SetStatus(ElementVolumeText.NothingToWriteText, StatusMessageType.Info);
            }

            return;
        }

        var validation = _settings.Validate();
        if (validation is not null)
        {
            SetStatus(validation, StatusMessageType.Error);
            return;
        }

        var categoryIds = _settings.SelectedCategoryIds;
        var settings = _settings.ToSettings();
        _settings.PersistBeforeRun();

        var uiApplication = _uiApplication;
        IsBusy = true;
        _progress.Show(ElementVolumeText.WriteProgressTitleText, uiApplication.MainWindowHandle);
        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(
                        ElementVolumeText.OpenDocumentToWriteText,
                        StatusMessageType.Error));
                    return;
                }

                // Id локальны для документа: запись строк другого документа попала бы в одноимённые
                // элементы, не имеющие отношения к расчёту.
                if (_documentKey is null || !string.Equals(_documentKey, DocumentIdentity.Key(document), StringComparison.Ordinal))
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(
                        ElementVolumeText.DifferentDocumentText,
                        StatusMessageType.Error));
                    return;
                }

                var result = _service.Write(document, categoryIds, settings, rows, _progress.Report);
                _dispatcher.InvokeIfNeeded(() =>
                {
                    ShowRows(rows);

                    if (!result.IsSuccess)
                    {
                        SetStatus(ElementVolumeText.DescribeIssue(result.Issue, settings.EffectiveParameterName, result.Detail), StatusMessageType.Error);
                        return;
                    }

                    if (!string.IsNullOrWhiteSpace(result.Detail))
                    {
                        SetStatus(
                            string.Format(CultureInfo.InvariantCulture, ElementVolumeText.WriteFailedText, result.Detail),
                            StatusMessageType.Error);
                        return;
                    }

                    SetStatus(
                        FormatWriteSummary(rows),
                        HasWriteProblems(rows) ? StatusMessageType.Error : StatusMessageType.Info);
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "ElementVolume: не удалось записать объём.");
                _dispatcher.InvokeIfNeeded(() => SetStatus(
                    string.Format(CultureInfo.InvariantCulture, ElementVolumeText.WriteFailedText, exception.Message),
                    StatusMessageType.Error));
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private bool CanWrite() => !IsBusy && Rows.Count > 0;

    /// <summary>Replaces the table rows with the projection of the given model rows.</summary>
    private void ShowRows(IReadOnlyList<VolumeRow> rows)
    {
        Rows.ReplaceAll(rows.Select(row => new VolumeRowViewModel(row)));
        IsEmpty = Rows.Count == 0;
        WriteCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Whether the calculation found rows the user has to resolve before the write.</summary>
    private static bool HasCalculationProblems(IReadOnlyList<VolumeRow> rows) => rows.Any(row =>
        row.Status is VolumeStatus.NoParameter
            or VolumeStatus.ReadOnly
            or VolumeStatus.WrongParameterType);

    /// <summary>Whether the write left rows that were not written because of a problem.</summary>
    private static bool HasWriteProblems(IReadOnlyList<VolumeRow> rows) => rows.Any(row =>
        row.Status is VolumeStatus.WriteError
            or VolumeStatus.WorksetNotEditable
            or VolumeStatus.NoParameter
            or VolumeStatus.ReadOnly
            or VolumeStatus.WrongParameterType);

    /// <summary>
    ///     The status after the calculation: the total and the rows to write, plus the counts of the
    ///     outcomes that need attention.
    /// </summary>
    private static string FormatCalculationSummary(IReadOnlyList<VolumeRow> rows, ElementVolumeSettings settings)
    {
        if (rows.Count == 0) return ElementVolumeText.NoElementsInCategoriesText;

        var message = string.Format(
            CultureInfo.InvariantCulture,
            ElementVolumeText.CalculatedSummaryFormatText,
            rows.Count,
            rows.Count(row => row.NeedsWrite));

        message = AppendCount(message, ElementVolumeText.NoVolumeSuffixFormatText, rows.Count(row => row.Status == VolumeStatus.NoVolume));
        message = AppendCount(message, ElementVolumeText.NoParameterSuffixFormatText, rows.Count(row => row.Status == VolumeStatus.NoParameter));
        message = AppendCount(message, ElementVolumeText.UnchangedSuffixFormatText, rows.Count(row => row.Status == VolumeStatus.Unchanged));
        message = AppendCount(message, ElementVolumeText.ReadOnlySuffixFormatText, rows.Count(row => row.Status == VolumeStatus.ReadOnly));
        message = AppendCount(message, ElementVolumeText.WrongTypeSuffixFormatText, rows.Count(row => row.Status == VolumeStatus.WrongParameterType));

        if (rows.Any(row => row.Status == VolumeStatus.NoParameter) && !settings.CreateProjectParameter)
            message += " " + ElementVolumeText.CreateParameterHintText;

        return message + ".";
    }

    /// <summary>
    ///     The status after the write: written, unchanged and errors, plus the skip counts that have
    ///     their own reason.
    /// </summary>
    private static string FormatWriteSummary(IReadOnlyList<VolumeRow> rows)
    {
        var message = string.Format(
            CultureInfo.InvariantCulture,
            ElementVolumeText.WrittenSummaryFormatText,
            rows.Count(row => row.Status == VolumeStatus.Written),
            rows.Count(row => row.Status == VolumeStatus.Unchanged),
            rows.Count(row => row.Status == VolumeStatus.WriteError));

        message = AppendCount(message, ElementVolumeText.WorksetSuffixFormatText, rows.Count(row => row.Status == VolumeStatus.WorksetNotEditable));
        message = AppendCount(message, ElementVolumeText.NoParameterSuffixFormatText, rows.Count(row => row.Status == VolumeStatus.NoParameter));
        message = AppendCount(message, ElementVolumeText.ReadOnlySuffixFormatText, rows.Count(row => row.Status == VolumeStatus.ReadOnly));
        message = AppendCount(message, ElementVolumeText.WrongTypeSuffixFormatText, rows.Count(row => row.Status == VolumeStatus.WrongParameterType));

        return message + ".";
    }

    private static string AppendCount(string message, string format, int count)
        => count > 0 ? message + string.Format(CultureInfo.InvariantCulture, format, count) : message;
}
