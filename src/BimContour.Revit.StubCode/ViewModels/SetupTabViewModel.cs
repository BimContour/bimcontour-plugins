using System;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.StubCode.Core.Definitions;
using BimContour.Revit.StubCode.Core.Results;
using BimContour.Revit.StubCode.Core.Settings;
using BimContour.Revit.StubCode.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.StubCode.ViewModels;

/// <summary>
///     Represents the data of the «Настройка» tab: the code parameter, the stub code and the overwrite
///     mode, plus the two run commands. The scan and the write run on the Revit thread through the
///     shared external-event executor and report their progress in the shared progress window.
/// </summary>
public sealed partial class SetupTabViewModel : StatusViewModelBase
{
    private readonly StubCodeEngine _engine;
    private readonly ResultsTabViewModel _resultsTab;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<SetupTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    [ObservableProperty] private string _codeParameterName = StubCodeDefaults.ParameterName;
    [ObservableProperty] private string _stubCode = StubCodeDefaults.StubCode;
    [ObservableProperty] private bool _overwriteExisting;
    [ObservableProperty] private bool _isBusy;

    /// <summary>
    ///     Raised on the UI thread after a check or a write fed the results table; the main view model
    ///     switches the window to «Результаты» and syncs its results-document tracker.
    /// </summary>
    public event Action? RunCompleted;

    public SetupTabViewModel(
        StubCodeEngine engine,
        ResultsTabViewModel resultsTab,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        JsonSettingsStore<AppSettings> store,
        ILogger<SetupTabViewModel> logger)
    {
        _engine = engine;
        _resultsTab = resultsTab;
        _revit = revit;
        _progress = progress;
        _store = store;
        _logger = logger;
    }

    partial void OnIsBusyChanged(bool value)
    {
        FindCommand.NotifyCanExecuteChanged();
        WriteCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    ///     Binds the tab to the window's UI application and fills the fields from the stored settings.
    ///     The live values are not saved anywhere on initialize: a check or a write persists them.
    /// </summary>
    public void Initialize(UIApplication uiApplication, AppSettings settings)
    {
        _uiApplication = uiApplication;
        CodeParameterName = settings.CodeParameterName;
        StubCode = settings.StubCode;
        OverwriteExisting = settings.OverwriteExisting;
    }

    /// <summary>Stores the live tab state into the settings object.</summary>
    public void ApplyTo(AppSettings settings)
    {
        settings.CodeParameterName = CodeParameterName.Trim();
        settings.StubCode = StubCode.Trim();
        settings.OverwriteExisting = OverwriteExisting;
    }

    /// <summary>Scans the model and fills the results table with the planned writes; no model change.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Find() => Run(write: false);

    /// <summary>Scans the model and writes the stub code in one transaction, then shows the outcome.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Write() => Run(write: true);

    /// <summary>Blocks both run commands while a run is queued or executing.</summary>
    private bool CanRun() => !IsBusy;

    private void Run(bool write)
    {
        var uiApplication = _uiApplication;
        if (uiApplication?.ActiveUIDocument is null)
        {
            SetStatus("Откройте документ, чтобы найти элементы, которые не отображаются в 3D.", StatusMessageType.Error);
            return;
        }

        StubCodeOptions options;
        try
        {
            options = StubCodeOptions.Normalize(CodeParameterName, StubCode, OverwriteExisting);
        }
        catch (ArgumentException exception)
        {
            // The only invalid input: an empty stub code. Nothing is scanned in that case.
            SetStatus(exception.Message + ".", StatusMessageType.Error);
            return;
        }

        SaveSettings();

        IsBusy = true;
        SetStatus(write ? "Запись кода-заглушки…" : "Поиск элементов, не отображаемых в 3D…", StatusMessageType.Info);
        _progress.Show(write ? "Запись кода-заглушки" : "Поиск элементов без 3D-представления", uiApplication.MainWindowHandle);

        _revit.Post(() =>
        {
            try
            {
                // The document is re-read on the Revit thread: the active document may have changed
                // while the action was queued.
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus("Документ закрыт — запуск отменён.", StatusMessageType.Error));
                    return;
                }

                // The key is computed in the API context that produced the rows: a document wrapper
                // is not stable across contexts, so the results keep the pre-computed string.
                var documentKey = DocumentIdentity.Key(document);

                if (write)
                {
                    var result = _engine.Apply(document, options, _progress.Report);
                    var summary = StubCodeText.RunSummary(result);
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        _resultsTab.ShowRun(result, summary, documentKey);
                        SetStatus(summary, result.Summary.HasProblems ? StatusMessageType.Error : StatusMessageType.Info);
                        RunCompleted?.Invoke();
                    });
                }
                else
                {
                    var plan = _engine.Find(document, options, _progress.Report);
                    var summary = StubCodeText.PlanSummary(plan);
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        _resultsTab.ShowPlan(plan, summary, documentKey);
                        SetStatus(summary, StatusMessageType.Info);
                        RunCompleted?.Invoke();
                    });
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "StubCode: не удалось выполнить операцию.");
                _dispatcher.InvokeIfNeeded(() => SetStatus("Не удалось выполнить: " + exception.Message, StatusMessageType.Error));
            }
            finally
            {
                // Strictly after the write and the UI update: a modal dialog must not appear over a
                // progress window stuck at 100 %, and a run must never leave the window open.
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    /// <summary>
    ///     Persists the live field values before a run. Best effort: an unwritable settings file must
    ///     not block the run the user asked for. Loaded first, so the saved window geometry and column
    ///     widths survive.
    /// </summary>
    private void SaveSettings()
    {
        try
        {
            var settings = _store.Load();
            ApplyTo(settings);
            _store.Save(settings);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "StubCode: не удалось сохранить настройки.");
        }
    }
}
