using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.SectionParameter.Core.Planning;
using BimContour.Revit.SectionParameter.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace BimContour.Revit.SectionParameter.ViewModels;

/// <summary>
///     Represents the data of the «Настройка» tab: the target parameter, the form table and the form
///     commands. On every open the stored per-document settings are merged with the document's
///     current forms; the tab is the shared source of state the other tabs derive their work from.
/// </summary>
public sealed partial class SetupTabViewModel : StatusViewModelBase
{
    private readonly SectionParameterEngine _engine;
    private readonly FormWorkspaceService _workspace;
    private readonly RevitTaskExecutor _revit;
    private readonly ResultsTabViewModel _results;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<SetupTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    /// <summary>
    ///     The <see cref="DocumentIdentity.Key"/> of the document the table was bound to, computed in
    ///     the context that bound it. Deferred refreshes compare pre-computed keys, because another
    ///     context's document wrapper cannot be dereferenced.
    /// </summary>
    private string? _attachedDocumentKey;

    [ObservableProperty] private string _targetParameterName = string.Empty;
    [ObservableProperty] private bool _isBusy;

    public ObservableCollection<string> AvailableParameters { get; } = new();

    public ObservableCollection<FormRowViewModel> Forms { get; } = new();

    public SetupTabViewModel(
        SectionParameterEngine engine,
        FormWorkspaceService workspace,
        RevitTaskExecutor revit,
        ResultsTabViewModel results,
        ProgressWindowService progress,
        ILogger<SetupTabViewModel> logger)
    {
        _engine = engine;
        _workspace = workspace;
        _revit = revit;
        _results = results;
        _progress = progress;
        _logger = logger;
    }

    partial void OnIsBusyChanged(bool value)
    {
        LoadFormsCommand.NotifyCanExecuteChanged();
        BuildFormsCommand.NotifyCanExecuteChanged();
        RunFillCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    ///     Binds the tab to the active document. Runs synchronously inside the command's API context:
    ///     loads the stored settings, lists the document's forms and parameters and merges them into
    ///     the table, so the window opens already filled.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;

        if (uiApplication.ActiveUIDocument is null)
        {
            _attachedDocumentKey = null;
            _dispatcher.InvokeIfNeeded(() =>
            {
                // Do not leave the previous document's table behind.
                AvailableParameters.Clear();
                Forms.Clear();
                TargetParameterName = string.Empty;
                SetStatus("Откройте документ, чтобы настроить секции.", StatusMessageType.Error);
            });
            return;
        }

        try
        {
            var document = uiApplication.ActiveUIDocument.Document;
            _attachedDocumentKey = DocumentIdentity.Key(document);

            var stored = new SectionSettingsStore(document).Load();
            var forms = _engine.ListForms(document);
            var parameterNames = _engine.ListParameterNames(document);
            var plan = FormPlanBuilder.Build(forms, stored);

            _dispatcher.InvokeIfNeeded(() =>
            {
                AvailableParameters.Clear();
                foreach (var name in parameterNames) AvailableParameters.Add(name);

                TargetParameterName = stored?.TargetParameterName ?? string.Empty;

                Forms.Clear();
                foreach (var row in plan)
                    Forms.Add(new FormRowViewModel(row.Key, row.Name, row.IsIncluded));

                SetStatus(string.Empty, StatusMessageType.Info);
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to load section settings.");
            _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось загрузить настройки: {exception.Message}", StatusMessageType.Error));
        }
    }

    /// <summary>
    ///     The form table's live state as portable plan rows, for the tabs that derive their work
    ///     from it. Call on the UI thread.
    /// </summary>
    public IReadOnlyList<FormPlanRow> ToPlanRows() =>
        Forms.Select(form => new FormPlanRow(form.Key, form.Name, form.IsIncluded)).ToList();

    /// <summary>
    ///     The tab's live state as the document settings. Call on the UI thread.
    /// </summary>
    public SectionParameterSettings BuildSettings()
    {
        var assignments = Forms
            .Select(form => new FormAssignment(form.Key, form.IsIncluded))
            .ToList();

        return new SectionParameterSettings(TargetParameterName.Trim(), assignments);
    }

    /// <summary>
    ///     Selects or clears the participation flag on every form row.
    /// </summary>
    public void SelectAll(bool select)
    {
        foreach (var form in Forms)
            form.IsIncluded = select;
    }

    /// <summary>
    ///     Re-reads the document's forms and merges them into the table. Called when the plugin window
    ///     regains focus — the user may have built forms in Revit's in-place editor meanwhile — and
    ///     after forms are copied from a file.
    /// </summary>
    public void RefreshForms()
    {
        var uiApplication = _uiApplication;
        if (uiApplication is null) return;

        var attachedKey = _attachedDocumentKey;
        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;

                // The user may have switched documents while the refresh was queued.
                if (document is null || attachedKey is null) return;
                if (!string.Equals(DocumentIdentity.Key(document), attachedKey, StringComparison.Ordinal)) return;

                RefreshForms(document);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "SectionParameter: не удалось обновить список форм.");
            }
        });
    }

    /// <summary>
    ///     Picks a .rvt project and copies its forms into the current document; the source file is
    ///     closed without saving and the form table is refreshed.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void LoadForms()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите проект Revit с формами",
            Filter = "Проект Revit (*.rvt)|*.rvt",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;

        var uiApplication = _uiApplication;
        var filePath = dialog.FileName;
        if (uiApplication is null) return;

        IsBusy = true;
        _progress.Show("Загрузка форм из файла", uiApplication.MainWindowHandle);
        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus("Откройте документ, чтобы загрузить формы.", StatusMessageType.Error));
                    return;
                }

                // The table belongs to the document bound when the window was opened: copying into
                // another active document would fill the table from the wrong document.
                var attachedKey = _attachedDocumentKey;
                if (attachedKey is null
                    || !string.Equals(DocumentIdentity.Key(document), attachedKey, StringComparison.Ordinal))
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(
                        "Активный документ изменился — окно привязано к другому документу. Переоткройте окно плагина.",
                        StatusMessageType.Error));
                    return;
                }

                _progress.Report(new ProgressReport("Открытие файла и копирование форм…", 0, 0));
                var result = _workspace.CopyFormsFromFile(uiApplication, filePath);
                RefreshForms(document);
                _dispatcher.InvokeIfNeeded(() => SetStatus(
                    FormatLoadResult(result),
                    result.CopiedCount > 0 ? StatusMessageType.Info : StatusMessageType.Error));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to load the forms from the file.");
                _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось загрузить формы: {exception.Message}", StatusMessageType.Error));
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    /// <summary>
    ///     Starts Revit's in-place form editor: Revit asks for the form's name, the user builds the
    ///     forms and finishes the editing; the table refreshes when the window regains focus.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void BuildForms()
    {
        var uiApplication = _uiApplication;
        if (uiApplication is null) return;

        IsBusy = true;
        _revit.Post(() =>
        {
            try
            {
                if (uiApplication.ActiveUIDocument is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus("Откройте документ, чтобы построить формы.", StatusMessageType.Error));
                    return;
                }

                var posted = _workspace.PostBuildForms(uiApplication);
                _dispatcher.InvokeIfNeeded(() => SetStatus(
                    posted
                        ? "Режим построения форм запущен: задайте имя формы и постройте её; таблица обновится при возврате в окно."
                        : "Revit сейчас не может запустить режим построения форм — завершите текущую команду и повторите.",
                    posted ? StatusMessageType.Info : StatusMessageType.Error));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to start the form building mode.");
                _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось запустить построение форм: {exception.Message}", StatusMessageType.Error));
            }
            finally
            {
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    /// <summary>
    ///     Blocks the commands while one of them is still queued or executing.
    /// </summary>
    private bool CanRun() => !IsBusy;

    /// <summary>
    ///     The user-facing result of the file load: the copied forms and, when Revit merged the
    ///     copied types into same-named types of the document, how many.
    /// </summary>
    private static string FormatLoadResult(FormLoadResult result)
    {
        if (result.CopiedCount == 0) return "В файле нет форм категории «Формы».";

        var message = $"Скопировано форм: {result.CopiedCount}.";
        if (result.DuplicateTypeCount > 0)
            message += $" Совпали с существующими типами: {result.DuplicateTypeCount} — использованы типы текущего документа.";

        return message;
    }

    /// <summary>
    ///     Re-reads the document's forms and merges them with the table's current state, so the rows
    ///     keep their flags while the new forms join excluded.
    /// </summary>
    private void RefreshForms(Document document)
    {
        var stored = BuildSettingsOnDispatcher();
        var forms = _engine.ListForms(document);
        var plan = FormPlanBuilder.Build(forms, stored);

        _dispatcher.InvokeIfNeeded(() =>
        {
            Forms.Clear();
            foreach (var row in plan)
                Forms.Add(new FormRowViewModel(row.Key, row.Name, row.IsIncluded));
        });
    }

    /// <summary>
    ///     Builds the settings on the UI thread: the observable collections are bound to WPF and must
    ///     not be read from the Revit callback thread directly.
    /// </summary>
    private SectionParameterSettings? BuildSettingsOnDispatcher()
    {
        SectionParameterSettings? settings = null;
        _dispatcher.InvokeIfNeeded(() => settings = BuildSettings());
        return settings;
    }
}
