using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.RoomPurpose.Core.Definitions;
using BimContour.Revit.RoomPurpose.Core.Rules;
using BimContour.Revit.RoomPurpose.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.RoomPurpose.ViewModels;

/// <summary>
///     Represents the «Назначение» tab: one condition chosen from the «Настройка» rules table and its
///     run, which writes that condition's value only to the doors it matches — every other door is
///     left untouched.
/// </summary>
public sealed partial class AssignTabViewModel : StatusViewModelBase
{
    private const string NoConditionsMessage =
        "На вкладке «Настройка» нет заполненных правил — добавьте условие, и оно появится здесь.";

    private readonly RoomPurposeEngine _engine;
    private readonly SetupTabViewModel _setup;
    private readonly RevitTaskExecutor _revit;
    private readonly ResultsTabViewModel _results;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<AssignTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    /// <summary>
    ///     The <see cref="DocumentIdentity.Key"/> of the document the tab belongs to, computed in the
    ///     command context. The document's managed wrapper is not stable across API contexts, so the
    ///     run compares pre-computed keys instead of the wrapper itself.
    /// </summary>
    private string? _attachedDocumentKey;

    [ObservableProperty] private AssignConditionRowViewModel? _selectedCondition;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _emptyMessage = NoConditionsMessage;
    [ObservableProperty] private string _targetParameterName = string.Empty;

    /// <summary>The complete rules of the «Настройка» tab, in their evaluation order.</summary>
    public ObservableCollection<AssignConditionRowViewModel> Conditions { get; } = new();

    /// <summary>
    ///     Raised on the UI thread after a successful run fed the results table; the main view model
    ///     uses it to sync its results-document tracker with the run's source document.
    /// </summary>
    public event Action? AssignmentCompleted;

    public AssignTabViewModel(
        RoomPurposeEngine engine,
        SetupTabViewModel setup,
        RevitTaskExecutor revit,
        ResultsTabViewModel results,
        ProgressWindowService progress,
        ILogger<AssignTabViewModel> logger)
    {
        _engine = engine;
        _setup = setup;
        _revit = revit;
        _results = results;
        _progress = progress;
        _logger = logger;
    }

    private bool CanRunAssignment() => !IsBusy && SelectedCondition is not null;

    partial void OnIsBusyChanged(bool value) => RunAssignmentCommand.NotifyCanExecuteChanged();

    partial void OnSelectedConditionChanged(AssignConditionRowViewModel? value) =>
        RunAssignmentCommand.NotifyCanExecuteChanged();

    /// <summary>
    ///     Binds the tab to the active document. The conditions themselves are rebuilt later, when the
    ///     tab becomes active, so they always mirror the live «Настройка» table.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;

        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null)
        {
            _attachedDocumentKey = null;
            _dispatcher.InvokeIfNeeded(() =>
            {
                ClearState();
                SetStatus("Откройте документ, чтобы назначить тип помещения.", StatusMessageType.Error);
            });
            return;
        }

        _attachedDocumentKey = DocumentIdentity.Key(document);

        _dispatcher.InvokeIfNeeded(() =>
        {
            RefreshConditions();
            SetStatus(string.Empty, StatusMessageType.Info);
        });
    }

    /// <summary>
    ///     Rebuilds the condition list from the live «Настройка» rules. Unusable (half-edited) rows are
    ///     skipped. Called on initialization and whenever the tab becomes active, so the list always
    ///     matches what the fill would use.
    /// </summary>
    public void RefreshConditions()
    {
        // A window opened without a document keeps its "open a document" message: there is nothing to
        // mirror from an unbound «Настройка» tab.
        if (_attachedDocumentKey is null) return;

        Conditions.Clear();
        SelectedCondition = null;
        TargetParameterName = _setup.TargetParameterName;

        foreach (var row in _setup.Rules)
        {
            var rule = new PurposeRule(
                row.Source,
                row.ParameterName.Trim(),
                row.ExpectedValue.Trim(),
                row.ResultValue.Trim(),
                row.NameMarker.Trim(),
                row.MatchMode,
                row.BaseResultFilter.Trim());

            if (rule.IsUsable) Conditions.Add(new AssignConditionRowViewModel(rule, Describe(rule)));
        }

        IsEmpty = Conditions.Count == 0;
        EmptyMessage = IsEmpty ? NoConditionsMessage : string.Empty;

        if (IsEmpty)
            SetStatus(NoConditionsMessage, StatusMessageType.Info);
        else if (StatusMessage == NoConditionsMessage)
            SetStatus(string.Empty, StatusMessageType.Info);
    }

    /// <summary>Remembers the row selected in the conditions grid, for the run command.</summary>
    public void SetSelectedCondition(AssignConditionRowViewModel? condition) => SelectedCondition = condition;

    /// <summary>
    ///     Writes the selected condition's value only to the doors it matches: the shared settings
    ///     (target parameter, door filter, room name parameter) are taken from the «Настройка» tab.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRunAssignment))]
    private void RunAssignment()
    {
        var uiApplication = _uiApplication;
        var selectedCondition = SelectedCondition;
        if (uiApplication is null || selectedCondition is null) return;

        var settings = _setup.BuildSettings();
        var validationMessage = RoomPurposeValidation.ValidateSettings(settings);
        if (validationMessage is not null)
        {
            SetStatus(validationMessage, StatusMessageType.Error);
            return;
        }

        var attachedDocumentKey = _attachedDocumentKey;
        if (attachedDocumentKey is null)
        {
            SetStatus("Откройте документ, чтобы назначить тип помещения.", StatusMessageType.Error);
            return;
        }

        IsBusy = true;
        _progress.Show("Назначение типа помещения", uiApplication.MainWindowHandle);
        _revit.Post(() =>
        {
            try
            {
                // The user may have switched documents while the window stayed open: the selected
                // condition and the settings must not be applied (and stored) elsewhere.
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null
                    || !string.Equals(DocumentIdentity.Key(document), attachedDocumentKey, StringComparison.Ordinal))
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(
                        "Настройки относятся к другому документу — откройте окно заново, чтобы привязать его к активному документу.",
                        StatusMessageType.Error));
                    return;
                }

                var summary = _engine.AssignRule(document, settings, selectedCondition.Rule, _progress.Report);

                _dispatcher.InvokeIfNeeded(() =>
                {
                    SetStatus(FormatSummary(summary), HasProblems(summary) ? StatusMessageType.Error : StatusMessageType.Info);
                    _results.SetResults(summary.Elements, document);
                    AssignmentCompleted?.Invoke();
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to assign the room type.");
                _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось назначить: {exception.Message}", StatusMessageType.Error));
            }
            finally
            {
                // The modal notifications can only be shown after the progress window is closed.
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    /// <summary>
    ///     Clears the tab, so the state of a previous document can never be run into another one. Call
    ///     on the UI thread.
    /// </summary>
    private void ClearState()
    {
        Conditions.Clear();
        SelectedCondition = null;
        TargetParameterName = string.Empty;
    }

    /// <summary>
    ///     Whether the summary reports something that needs the user's attention: failures and
    ///     unwritable elements. Elements under another condition are expected and stay informational.
    /// </summary>
    private static bool HasProblems(RoomFillSummary summary) =>
        summary.FailedCount > 0
        || summary.MissingParameterCount > 0
        || summary.ReadOnlyCount > 0;

    private static string FormatSummary(RoomFillSummary summary)
    {
        var parts = new List<string>
        {
            $"Назначено: {summary.AppliedCount}",
            $"без изменений: {summary.UnchangedCount}",
            $"без параметра: {summary.MissingParameterCount}",
            $"только чтение: {summary.ReadOnlyCount}",
            $"ошибок: {summary.FailedCount}"
        };
        if (summary.UnmatchedCount > 0)
            parts.Add($"не подошли под условие: {summary.UnmatchedCount}");
        if (summary.ExcludedCount > 0)
            parts.Add($"исключено фильтром: {summary.ExcludedCount}");

        var message = string.Join(", ", parts) + ".";
        if (!summary.DocumentSaved)
            message += " Документ не сохранён — сохраните его вручную, иначе настройки потеряются при закрытии.";

        return message;
    }

    /// <summary>The readable condition of one rule row, shown in the conditions grid.</summary>
    private static string Describe(PurposeRule rule)
    {
        var condition = rule.Source switch
        {
            RuleSource.Hatch => "Люк: элемент является люком",
            RuleSource.ElementName => $"Имя семейства или типоразмера содержит «{rule.NameMarker}»",
            RuleSource.WallHost => $"Стена-основа: «{rule.ParameterName}» = «{rule.ExpectedValue}»",
            RuleSource.Rooms =>
                $"Помещения: «{rule.ParameterName}» = «{rule.ExpectedValue}» ({MatchModeLabel(rule.MatchMode)})",
            RuleSource.RoomsPair =>
                $"Помещения (разные): «{rule.ParameterName}»: одно содержит «{rule.ExpectedValue}», другое — «{rule.NameMarker}»",
            RuleSource.RoomsNamed => string.IsNullOrWhiteSpace(rule.ExpectedValue)
                ? $"Помещения (имя): имя содержит «{rule.NameMarker}» ({MatchModeLabel(rule.MatchMode)})"
                : $"Помещения (имя): имя содержит «{rule.NameMarker}», «{rule.ParameterName}» = «{rule.ExpectedValue}» ({MatchModeLabel(rule.MatchMode)})",
            _ => rule.Source.ToString()
        };

        return string.IsNullOrWhiteSpace(rule.BaseResultFilter)
            ? condition
            : $"{condition}; только если тип = «{rule.BaseResultFilter}»";
    }

    private static string MatchModeLabel(RoomsMatchMode mode) =>
        mode == RoomsMatchMode.All ? "оба помещения" : "хотя бы одно";
}
