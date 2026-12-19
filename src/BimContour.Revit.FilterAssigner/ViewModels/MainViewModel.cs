using System;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using BimContour.Revit.FilterAssigner.Models;
using BimContour.Revit.FilterAssigner.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>
///     Represents the data and commands for the plugin window: the four tab view models and the
///     shared instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    /// <summary>The index of the «Результаты» tab; a completed assignment switches to it.</summary>
    public const int ResultsTabIndex = 1;

    private readonly DocumentIdentityTracker _resultsDocument = new();
    private readonly RevitTaskExecutor _revit;
    private readonly DocumentSettingsStore _documentSettings;
    private readonly JsonSettingsStore<AppSettings> _settingsStore;
    private readonly ILogger<MainViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private bool _documentEventsAttached;
    private bool _batchRequested;

    [ObservableProperty] private int _selectedTabIndex;

    public MainViewModel(
        AssignmentTabViewModel assignment,
        ResultsTabViewModel results,
        PresetsViewModel presets,
        SettingsTabViewModel settings,
        RevitTaskExecutor revit,
        DocumentSettingsStore documentSettings,
        JsonSettingsStore<AppSettings> settingsStore,
        ILogger<MainViewModel> logger,
        InstructionManager instruction)
        : base(instruction)
    {
        Assignment = assignment;
        Results = results;
        Presets = presets;
        Settings = settings;
        _revit = revit;
        _documentSettings = documentSettings;
        _settingsStore = settingsStore;
        _logger = logger;

        presets.PresetActivated += configuration =>
        {
            Assignment.ApplyConfiguration(configuration);
            SelectedTabIndex = 0;
        };

        presets.PresetsBatchActivated += configurations =>
        {
            // The completion message on the presets tab belongs to a run started there: a run from the
            // assignment form leaves that tab's status alone. A guard hit inside ApplyBatch starts
            // nothing, so it must not arm the message either.
            _batchRequested = configurations.Count > 0 && !Assignment.IsApplying;
            Assignment.ApplyBatch(configurations);
        };

        // The presets tab disables its batch action for the whole run, including a run started from
        // the assignment form: two runs must never share the engine and the progress window.
        assignment.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(AssignmentTabViewModel.IsApplying)) return;

            Presets.IsApplying = Assignment.IsApplying;
            // A run that ended without a completion (for example, no active document) must not leave
            // the batch message armed for the next single run; say that it failed instead of leaving
            // the «running» line on the presets tab, whose tab is where the user started it.
            if (!Assignment.IsApplying && _batchRequested)
            {
                _batchRequested = false;
                Presets.StatusMessage = "Пакетное назначение не выполнено: подробности — на вкладке «Назначение».";
            }
        };

        assignment.AssignmentCompleted += run =>
        {
            Results.Show(run);
            // The results remember their document; sync it so the next Initialize does not reset
            // a run made after the document was switched while the window stayed open.
            _resultsDocument.Remember(Results.SourceDocumentKey);
            SelectedTabIndex = ResultsTabIndex;
            ReportBatchCompletion(run);
        };
    }

    public AssignmentTabViewModel Assignment { get; }

    public ResultsTabViewModel Results { get; }

    public PresetsViewModel Presets { get; }

    public SettingsTabViewModel Settings { get; }

    /// <summary>Binds the tab view models to the active document and restores its configuration.</summary>
    public void Initialize(UIApplication uiApplication)
    {
        // The selection command needs the current UI application; the rows themselves survive an
        // ordinary reopen and are cleared only when the document actually changes below.
        Results.Attach(uiApplication);

        if (_resultsDocument.HasChanged(uiApplication.ActiveUIDocument?.Document))
            Results.Reset();

        Assignment.Initialize(uiApplication);
        Presets.Initialize();
        Settings.Initialize(uiApplication);
        AttachDocumentEvents(uiApplication);
        RestoreConfiguration(uiApplication);
    }

    /// <summary>
    ///     Refreshes the catalogs when a document is opened after the window was shown without one.
    ///     Subscribed once, after the first window open; event args are never touched after the
    ///     callback returns.
    /// </summary>
    private void AttachDocumentEvents(UIApplication uiApplication)
    {
        if (_documentEventsAttached) return;

        _documentEventsAttached = true;
        uiApplication.Application.DocumentOpened += OnDocumentOpened;
    }

    private void OnDocumentOpened(object? sender, DocumentOpenedEventArgs args) => Assignment.RefreshCatalogs();

    /// <summary>
    ///     Confirms a finished batch run on the presets tab. A preset the engine refused is counted
    ///     as one error; the row-level failures are listed on the results tab.
    /// </summary>
    private void ReportBatchCompletion(AssignmentRunResult run)
    {
        if (!_batchRequested) return;
        _batchRequested = false;

        var errors = run.Presets.Count(preset => preset.Error is not null);
        Presets.StatusMessage = errors == 0
            ? $"Пакетное назначение завершено: пресетов {run.Presets.Count}."
            : $"Пакетное назначение завершено: пресетов {run.Presets.Count}, ошибок: {errors}.";
    }

    /// <summary>
    ///     Restores the configuration stored inside the document when the setting is enabled. The
    ///     document read runs on the Revit thread; the form is filled on the dispatcher afterwards.
    /// </summary>
    private void RestoreConfiguration(UIApplication uiApplication)
    {
        if (!_settingsStore.Load().RestoreOnOpen) return;

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null) return;

                var configuration = _documentSettings.Load(document);
                if (configuration is null) return;

                _dispatcher.InvokeIfNeeded(() => Assignment.ApplyConfiguration(
                    configuration,
                    $"Восстановлена конфигурация «{configuration.Name}»."));
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "FilterAssigner: не удалось восстановить конфигурацию документа.");
            }
        });
    }
}
