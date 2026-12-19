using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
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
///     Represents the data of the «Настройка» tab: the target parameter, the door filter and the
///     editable rules table. On every open the stored per-document settings are loaded; the tab is
///     the single source of the run settings.
/// </summary>
public sealed partial class SetupTabViewModel : StatusViewModelBase
{
    private readonly RoomPurposeEngine _engine;
    private readonly RevitTaskExecutor _revit;
    private readonly ResultsTabViewModel _results;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<SetupTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    /// <summary>The document the tab's live state belongs to; set by <see cref="Initialize"/>.</summary>
    private Document? _attachedDocument;

    /// <summary>
    ///     The <see cref="DocumentIdentity.Key"/> of <see cref="_attachedDocument"/>, computed in the
    ///     binding context. A document's managed wrapper is not stable across API contexts, so the
    ///     run compares pre-computed keys instead of the wrapper itself.
    /// </summary>
    private string? _attachedDocumentKey;

    [ObservableProperty] private string _targetParameterName = string.Empty;
    [ObservableProperty] private string _doorFilterParameterName = PurposeRuleSet.DefaultDoorFilterParameterName;
    [ObservableProperty] private FilterModeOption _selectedFilterModeOption;
    [ObservableProperty] private string _doorFilterValue = string.Empty;
    [ObservableProperty] private string _defaultResult = string.Empty;
    [ObservableProperty] private string _roomNameParameterName = PurposeRuleSet.DefaultRoomNameParameterName;
    [ObservableProperty] private RuleRowViewModel? _selectedRule;
    [ObservableProperty] private bool _isBusy;

    public ObservableCollection<string> AvailableParameters { get; } = new();

    public ObservableCollection<FilterModeOption> FilterModeOptions { get; } = new();

    public ObservableCollection<RuleRowViewModel> Rules { get; } = new();

    /// <summary>The fixed options of the rooms match mode combo.</summary>
    public IReadOnlyList<RoomsMatchModeOption> RoomsMatchModeOptions { get; } = new[]
    {
        new RoomsMatchModeOption(RoomsMatchMode.All, "Оба помещения"),
        new RoomsMatchModeOption(RoomsMatchMode.Any, "Хотя бы одно")
    };

    /// <summary>The fixed options of the rule source combo.</summary>
    public IReadOnlyList<RuleSourceOption> RuleSourceOptions { get; } = new[]
    {
        new RuleSourceOption(RuleSource.Hatch, "Люк"),
        new RuleSourceOption(RuleSource.ElementName, "Имя элемента"),
        new RuleSourceOption(RuleSource.WallHost, "Стена-основа"),
        new RuleSourceOption(RuleSource.Rooms, "Помещения"),
        new RuleSourceOption(RuleSource.RoomsPair, "Помещения (разные)"),
        new RuleSourceOption(RuleSource.RoomsNamed, "Помещения (имя)")
    };

    /// <summary>
    ///     Raised on the UI thread after a successful run fed the results table; the main view model
    ///     uses it to sync its results-document tracker with the run's source document.
    /// </summary>
    public event Action? FillCompleted;

    public SetupTabViewModel(
        RoomPurposeEngine engine,
        RevitTaskExecutor revit,
        ResultsTabViewModel results,
        ProgressWindowService progress,
        ILogger<SetupTabViewModel> logger)
    {
        _engine = engine;
        _revit = revit;
        _results = results;
        _progress = progress;
        _logger = logger;

        FilterModeOptions.Add(new FilterModeOption(DoorFilterMode.All, "Все двери"));
        FilterModeOptions.Add(new FilterModeOption(DoorFilterMode.HasValue, "Параметр заполнен"));
        FilterModeOptions.Add(new FilterModeOption(DoorFilterMode.Equals, "Равно значению"));
        _selectedFilterModeOption = FilterModeOptions[1];

        // The rule order is the evaluation order: every change of the collection renumbers the rows,
        // so the «№» column always matches the current order.
        Rules.CollectionChanged += (_, _) => RenumberRules();
    }

    partial void OnIsBusyChanged(bool value)
    {
        RunFillCommand.NotifyCanExecuteChanged();
        AddRuleCommand.NotifyCanExecuteChanged();
        RemoveRuleCommand.NotifyCanExecuteChanged();
        MoveRuleUpCommand.NotifyCanExecuteChanged();
        MoveRuleDownCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedFilterModeOptionChanged(FilterModeOption value) =>
        OnPropertyChanged(nameof(IsDoorFilterValueEnabled));

    partial void OnSelectedRuleChanged(RuleRowViewModel? value)
    {
        RemoveRuleCommand.NotifyCanExecuteChanged();
        MoveRuleUpCommand.NotifyCanExecuteChanged();
        MoveRuleDownCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The filter value field is only meaningful in the «Равно значению» mode.</summary>
    public bool IsDoorFilterValueEnabled => SelectedFilterModeOption.Mode == DoorFilterMode.Equals;

    /// <summary>
    ///     Binds the tab to the active document. Runs synchronously inside the command's API context:
    ///     loads the stored settings (or the built-in defaults for a fresh document), so the window
    ///     opens already filled. The parameter-name catalog scans the whole model and is loaded
    ///     through a posted action — the window must show first instead of freezing the command.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;

        if (uiApplication.ActiveUIDocument is null)
        {
            _attachedDocument = null;
            _attachedDocumentKey = null;
            _dispatcher.InvokeIfNeeded(() => ClearState("Откройте документ, чтобы настроить заполнение.", StatusMessageType.Error));
            return;
        }

        try
        {
            var document = uiApplication.ActiveUIDocument.Document;
            _attachedDocument = document;
            _attachedDocumentKey = DocumentIdentity.Key(document);
            var stored = new RoomSettingsStore(document).Load() ?? PurposeRuleSet.CreateDefault();

            _dispatcher.InvokeIfNeeded(() =>
            {
                AvailableParameters.Clear();

                TargetParameterName = stored.TargetParameterName;
                DoorFilterParameterName = stored.DoorFilterParameterName;
                SelectedFilterModeOption = ResolveFilterModeOption(stored.DoorFilterMode);
                DoorFilterValue = stored.DoorFilterValue;
                DefaultResult = stored.DefaultResult;
                RoomNameParameterName = stored.RoomNameParameterName;

                Rules.Clear();
                foreach (var rule in stored.Rules)
                    Rules.Add(new RuleRowViewModel(
                        rule.Source,
                        rule.ParameterName,
                        rule.ExpectedValue,
                        rule.ResultValue,
                        rule.NameMarker,
                        rule.MatchMode,
                        rule.BaseResultFilter));

                SetStatus(string.Empty, StatusMessageType.Info);
            });

            _revit.Post(() => LoadParameterNames(document));
        }
        catch (Exception exception)
        {
            _attachedDocument = null;
            _attachedDocumentKey = null;
            _logger.LogError(exception, "Failed to load room purpose settings.");
            _dispatcher.InvokeIfNeeded(() => ClearState($"Не удалось загрузить настройки: {exception.Message}", StatusMessageType.Error));
        }
    }

    /// <summary>
    ///     Loads the parameter-name catalog on the Revit thread and feeds the combos. A stale result
    ///     (the user switched documents while it loaded) is dropped, so it cannot overwrite the
    ///     current tab's suggestions.
    /// </summary>
    private void LoadParameterNames(Document document)
    {
        try
        {
            var names = _engine.ListParameterNames(document);

            _dispatcher.InvokeIfNeeded(() =>
            {
                if (!ReferenceEquals(_attachedDocument, document)) return;

                AvailableParameters.Clear();
                foreach (var name in names) AvailableParameters.Add(name);
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to list parameter names.");
        }
    }

    /// <summary>
    ///     Clears every field of the tab, so the state of a previous document can never be run into
    ///     or saved over another one. Call on the UI thread.
    /// </summary>
    private void ClearState(string message, StatusMessageType type)
    {
        AvailableParameters.Clear();
        Rules.Clear();
        TargetParameterName = string.Empty;
        DoorFilterParameterName = PurposeRuleSet.DefaultDoorFilterParameterName;
        SelectedFilterModeOption = FilterModeOptions[1];
        DoorFilterValue = string.Empty;
        DefaultResult = string.Empty;
        RoomNameParameterName = PurposeRuleSet.DefaultRoomNameParameterName;
        SelectedRule = null;
        SetStatus(message, type);
    }

    /// <summary>
    ///     The tab's live state as the run settings. Call on the UI thread.
    /// </summary>
    public PurposeRuleSet BuildSettings()
    {
        var rules = Rules
            .Select(row => new PurposeRule(
                row.Source,
                row.ParameterName.Trim(),
                row.ExpectedValue.Trim(),
                row.ResultValue.Trim(),
                row.NameMarker.Trim(),
                row.MatchMode,
                row.BaseResultFilter.Trim()))
            .ToList();

        return new PurposeRuleSet(
            TargetParameterName.Trim(),
            SelectedFilterModeOption.Mode,
            DoorFilterValue.Trim(),
            DefaultResult.Trim(),
            rules,
            RoomNameParameterName.Trim(),
            DoorFilterParameterName.Trim());
    }

    /// <summary>Renumbers the rules table rows after the order changed, so «№» matches it.</summary>
    private void RenumberRules()
    {
        for (var index = 0; index < Rules.Count; index++)
            Rules[index].Number = index + 1;
    }

    /// <summary>Remembers the row selected in the rules grid, for the remove/move commands.</summary>
    public void SetSelectedRule(RuleRowViewModel? rule) => SelectedRule = rule;

    /// <summary>Appends a new empty rule row; the user fills it in the table.</summary>
    [RelayCommand(CanExecute = nameof(CanEditRules))]
    private void AddRule()
    {
        Rules.Add(new RuleRowViewModel(
            RuleSource.WallHost,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            RoomsMatchMode.Any,
            string.Empty));
        SelectedRule = Rules[Rules.Count - 1];
    }

    [RelayCommand(CanExecute = nameof(CanRemoveRule))]
    private void RemoveRule()
    {
        var index = Rules.IndexOf(SelectedRule!);
        if (index < 0) return;

        Rules.RemoveAt(index);
        SelectedRule = index < Rules.Count ? Rules[index] : index > 0 ? Rules[index - 1] : null;
    }

    [RelayCommand(CanExecute = nameof(CanMoveRuleUp))]
    private void MoveRuleUp()
    {
        var index = Rules.IndexOf(SelectedRule!);
        if (index <= 0) return;

        Rules.Move(index, index - 1);
        SelectedRule = Rules[index - 1];
    }

    [RelayCommand(CanExecute = nameof(CanMoveRuleDown))]
    private void MoveRuleDown()
    {
        var index = Rules.IndexOf(SelectedRule!);
        if (index < 0 || index >= Rules.Count - 1) return;

        Rules.Move(index, index + 1);
        SelectedRule = Rules[index + 1];
    }

    /// <summary>Blocks the run and the rule editing while a run is queued or executing.</summary>
    private bool CanEditRules() => !IsBusy;

    private bool CanRemoveRule() => SelectedRule is not null && !IsBusy;

    private bool CanMoveRuleUp() => SelectedRule is not null && !IsBusy && Rules.IndexOf(SelectedRule) > 0;

    private bool CanMoveRuleDown() =>
        SelectedRule is not null && !IsBusy
        && Rules.IndexOf(SelectedRule) >= 0
        && Rules.IndexOf(SelectedRule) < Rules.Count - 1;

    private FilterModeOption ResolveFilterModeOption(DoorFilterMode mode) =>
        FilterModeOptions.FirstOrDefault(option => option.Mode == mode) ?? FilterModeOptions[1];
}
