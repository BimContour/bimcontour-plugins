using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.CurtainWallRounding.Core.Rounding;
using BimContour.Revit.CurtainWallRounding.Localization;
using BimContour.Revit.CurtainWallRounding.Models;
using BimContour.Revit.CurtainWallRounding.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace BimContour.Revit.CurtainWallRounding.ViewModels;

/// <summary>
///     The «Округление» tab: the rounding settings and the two commands. «Рассчитать» scans the
///     curtain walls and fills the results table without changing the model; «Округлить» applies the
///     planned lengths in one undoable operation. The work runs on the Revit thread through the
///     shared external-event executor and reports its progress in the shared progress window.
/// </summary>
public sealed partial class SetupTabViewModel : StatusViewModelBase
{
    private readonly CurtainWallRoundingService _service;
    private readonly ResultsTabViewModel _resultsTab;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<SetupTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private List<RoundingRow> _planRows = new();
    private string? _planDocumentKey;
    private bool _hasPlan;
    private bool _initializing;

    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial ChoiceOption<RoundingDirection> SelectedDirectionOption { get; set; }
    [ObservableProperty] public partial ChoiceOption<AnchorMode> SelectedAnchorOption { get; set; }
    [ObservableProperty] public partial ChoiceOption<RoundingScope> SelectedScopeOption { get; set; }

    /// <summary>Creates the tab and its localized option lists.</summary>
    public SetupTabViewModel(
        CurtainWallRoundingService service,
        ResultsTabViewModel resultsTab,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        JsonSettingsStore<AppSettings> store,
        ILogger<SetupTabViewModel> logger)
    {
        _service = service;
        _resultsTab = resultsTab;
        _revit = revit;
        _progress = progress;
        _store = store;
        _logger = logger;

        DirectionOptions =
        [
            new ChoiceOption<RoundingDirection>(RoundingDirection.Nearest, CurtainWallRoundingText.DirectionNearestText),
            new ChoiceOption<RoundingDirection>(RoundingDirection.Up, CurtainWallRoundingText.DirectionUpText),
            new ChoiceOption<RoundingDirection>(RoundingDirection.Down, CurtainWallRoundingText.DirectionDownText)
        ];
        AnchorOptions =
        [
            new ChoiceOption<AnchorMode>(AnchorMode.Auto, CurtainWallRoundingText.AnchorAutoText),
            new ChoiceOption<AnchorMode>(AnchorMode.Start, CurtainWallRoundingText.AnchorStartText),
            new ChoiceOption<AnchorMode>(AnchorMode.End, CurtainWallRoundingText.AnchorEndText),
            new ChoiceOption<AnchorMode>(AnchorMode.Center, CurtainWallRoundingText.AnchorCenterText)
        ];
        ScopeOptions =
        [
            new ChoiceOption<RoundingScope>(RoundingScope.AllDocument, CurtainWallRoundingText.ScopeAllText),
            new ChoiceOption<RoundingScope>(RoundingScope.SelectedOnly, CurtainWallRoundingText.ScopeSelectionText)
        ];

        SelectedDirectionOption = DirectionOptions[0];
        SelectedAnchorOption = AnchorOptions[0];
        SelectedScopeOption = ScopeOptions[0];
    }

    /// <summary>Raised on the UI thread after a calculation or a rounding run filled the results table.</summary>
    public event Action? RunCompleted;

    /// <summary>The rounding direction choices.</summary>
    public IReadOnlyList<ChoiceOption<RoundingDirection>> DirectionOptions { get; }

    /// <summary>The anchor choices.</summary>
    public IReadOnlyList<ChoiceOption<AnchorMode>> AnchorOptions { get; }

    /// <summary>The scope choices.</summary>
    public IReadOnlyList<ChoiceOption<RoundingScope>> ScopeOptions { get; }

    /// <summary>Whether the settings can still be changed; false while a run is queued or executing.</summary>
    public bool CanEditOptions => !IsBusy;

    partial void OnIsBusyChanged(bool value)
    {
        CalculateCommand.NotifyCanExecuteChanged();
        ApplyCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanEditOptions));
    }

    partial void OnSelectedDirectionOptionChanged(ChoiceOption<RoundingDirection> value) => OnOptionChanged();

    partial void OnSelectedAnchorOptionChanged(ChoiceOption<AnchorMode> value) => OnOptionChanged();

    partial void OnSelectedScopeOptionChanged(ChoiceOption<RoundingScope> value) => OnOptionChanged();

    /// <summary>
    ///     Binds the tab to the active document and loads the saved settings. Called on the Revit
    ///     thread by the ribbon command. The plan of the same document survives a window reopen.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;
        var settings = _store.Load();

        _initializing = true;
        var optionsChanged = SelectedDirectionOption.Value != settings.Direction
            || SelectedAnchorOption.Value != settings.Anchor
            || SelectedScopeOption.Value != settings.Scope;
        SelectedDirectionOption = FindOption(DirectionOptions, settings.Direction);
        SelectedAnchorOption = FindOption(AnchorOptions, settings.Anchor);
        SelectedScopeOption = FindOption(ScopeOptions, settings.Scope);
        _initializing = false;

        if (optionsChanged) ResetPlan();

        var documentKey = DocumentIdentity.Key(uiApplication.ActiveUIDocument?.Document);
        if (_hasPlan && !string.Equals(_planDocumentKey, documentKey, StringComparison.Ordinal))
        {
            ResetPlan();
            SetStatus(CurtainWallRoundingText.DocumentChangedText, StatusMessageType.Error);
        }
    }

    /// <summary>Scans the active document and fills the results table with the planned lengths.</summary>
    [RelayCommand(CanExecute = nameof(CanCalculate))]
    private void Calculate()
    {
        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus(CurtainWallRoundingText.NoDocumentText, StatusMessageType.Error);
            return;
        }

        SaveSettings();
        var direction = SelectedDirectionOption.Value;
        var scope = SelectedScopeOption.Value;
        IsBusy = true;
        SetStatus(CurtainWallRoundingText.CalculatingStatusText, StatusMessageType.Info);

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(CurtainWallRoundingText.NoDocumentText, StatusMessageType.Error));
                    return;
                }

                var documentKey = DocumentIdentity.Key(document);
                ICollection<ElementId>? selectedIds = null;
                if (scope == RoundingScope.SelectedOnly)
                {
                    selectedIds = uiApplication.ActiveUIDocument?.Selection.GetElementIds() ?? new List<ElementId>();
                }

                var scan = _service.Scan(document, direction, scope, selectedIds);
                var summary = BuildPlanSummary(scan, scope);
                var rows = scan.Rows.ToList();
                _dispatcher.InvokeIfNeeded(() =>
                {
                    _planRows = rows;
                    _planDocumentKey = documentKey;
                    _hasPlan = true;
                    _resultsTab.Show(rows, summary);
                    SetStatus(summary, StatusMessageType.Info);
                    ApplyCommand.NotifyCanExecuteChanged();
                    RunCompleted?.Invoke();
                });
            }
            catch (Exception exception) when (exception is RevitException or InvalidOperationException)
            {
                _logger.LogError(exception, "CurtainWallRounding: не удалось рассчитать длины витражей.");
                _dispatcher.InvokeIfNeeded(() => SetStatus(
                    string.Format(CultureInfo.CurrentCulture, CurtainWallRoundingText.FailedFormatText, exception.Message),
                    StatusMessageType.Error));
            }
            finally
            {
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private bool CanCalculate() => !IsBusy;

    /// <summary>Applies the planned lengths of the results table on the Revit thread.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        var uiApplication = _uiApplication;
        if (uiApplication is null || !_hasPlan) return;

        SaveSettings();
        var anchor = SelectedAnchorOption.Value;
        var rows = _planRows;
        var expectedKey = _planDocumentKey;
        IsBusy = true;
        SetStatus(CurtainWallRoundingText.ApplyingStatusText, StatusMessageType.Info);
        _progress.Show(CurtainWallRoundingText.ProgressWindowTitleText, uiApplication.MainWindowHandle);
        _progress.Report(new ProgressReport(
            CurtainWallRoundingText.ProgressPreparingText,
            0,
            Math.Max(1, rows.Count(row => row.Status == RoundingRowStatus.Planned))));

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _progress.Close();
                    _dispatcher.InvokeIfNeeded(() => SetStatus(CurtainWallRoundingText.NoDocumentText, StatusMessageType.Error));
                    return;
                }

                var documentKey = DocumentIdentity.Key(document);
                if (!string.Equals(expectedKey, documentKey, StringComparison.Ordinal))
                {
                    _progress.Close();
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        ResetPlan();
                        SetStatus(CurtainWallRoundingText.DocumentChangedText, StatusMessageType.Error);
                    });
                    return;
                }

                var result = _service.Apply(document, rows, anchor, _progress.Report);
                var summary = BuildRunSummary(rows);
                _progress.Close();

                _dispatcher.InvokeIfNeeded(() =>
                {
                    _resultsTab.Show(rows, summary);
                    if (result.Issue == RoundingRunIssue.ReadOnlyDocument)
                    {
                        SetStatus(CurtainWallRoundingText.ReadOnlyDocumentText, StatusMessageType.Error);
                    }
                    else if (result.Issue == RoundingRunIssue.TransactionFailed)
                    {
                        var detail = string.IsNullOrWhiteSpace(result.Detail)
                            ? CurtainWallRoundingText.TransactionFailedText
                            : string.Format(CultureInfo.CurrentCulture, CurtainWallRoundingText.FailedFormatText, result.Detail);
                        SetStatus(detail, StatusMessageType.Error);
                    }
                    else
                    {
                        var hasProblems = rows.Any(row => row.Status is RoundingRowStatus.Error
                            or RoundingRowStatus.WorksetNotEditable
                            or RoundingRowStatus.NotFound);
                        SetStatus(summary, hasProblems ? StatusMessageType.Error : StatusMessageType.Info);
                    }

                    ApplyCommand.NotifyCanExecuteChanged();
                    RunCompleted?.Invoke();
                });
            }
            catch (Exception exception) when (exception is RevitException or InvalidOperationException)
            {
                _logger.LogError(exception, "CurtainWallRounding: не удалось округлить длины витражей.");
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() =>
                {
                    ResetPlan();
                    SetStatus(
                        string.Format(CultureInfo.CurrentCulture, CurtainWallRoundingText.FailedFormatText, exception.Message),
                        StatusMessageType.Error);
                });
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private bool CanApply() => !IsBusy && _hasPlan && _planRows.Any(row => row.Status == RoundingRowStatus.Planned);

    private void OnOptionChanged()
    {
        if (_initializing || !_hasPlan) return;

        ResetPlan();
        SetStatus(CurtainWallRoundingText.SettingsChangedText, StatusMessageType.Info);
    }

    private void ResetPlan()
    {
        _planRows = new List<RoundingRow>();
        _planDocumentKey = null;
        _hasPlan = false;
        _resultsTab.Reset();
        ApplyCommand.NotifyCanExecuteChanged();
    }

    private static string BuildPlanSummary(RoundingScanResult scan, RoundingScope scope)
    {
        var rows = scan.Rows;
        var summary = CurtainWallRoundingText.PlanSummary(
            rows.Count,
            rows.Count(row => row.Status == RoundingRowStatus.Planned),
            rows.Count(row => row.Status == RoundingRowStatus.AlreadyMultiple),
            rows.Count(row => row.Status == RoundingRowStatus.Unsupported));
        if (scope == RoundingScope.SelectedOnly)
        {
            summary += " " + CurtainWallRoundingText.SelectionNote(
                scan.SelectedCount,
                rows.Count,
                scan.IgnoredSelectionCount);
        }

        return summary;
    }

    private static string BuildRunSummary(IReadOnlyList<RoundingRow> rows)
    {
        var rounded = rows.Count(row => row.Status == RoundingRowStatus.Rounded);
        var errors = rows.Count(row => row.Status == RoundingRowStatus.Error);
        var worksets = rows.Count(row => row.Status == RoundingRowStatus.WorksetNotEditable);
        var notFound = rows.Count(row => row.Status == RoundingRowStatus.NotFound);
        var unchanged = rows.Count(row => row.Status == RoundingRowStatus.AlreadyMultiple);
        var skipped = rows.Count(row => row.Status == RoundingRowStatus.Unsupported);
        return CurtainWallRoundingText.BuildRunSummary(
            rounded,
            rounded + errors + worksets + notFound,
            errors,
            worksets,
            notFound,
            unchanged,
            skipped);
    }

    private void SaveSettings()
    {
        try
        {
            var settings = _store.Load();
            settings.Direction = SelectedDirectionOption.Value;
            settings.Anchor = SelectedAnchorOption.Value;
            settings.Scope = SelectedScopeOption.Value;
            _store.Save(settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SerializationException)
        {
            _logger.LogWarning(exception, "CurtainWallRounding: не удалось сохранить настройки.");
        }
    }

    private static ChoiceOption<TValue> FindOption<TValue>(
        IReadOnlyList<ChoiceOption<TValue>> options,
        TValue value) where TValue : struct =>
        options.FirstOrDefault(option => EqualityComparer<TValue>.Default.Equals(option.Value, value)) ?? options[0];
}
