using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Library;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     Represents the «Контекст проекта» tab: the project documentation files of the active
///     document and the shared «Контексты моделей» folder. The built-in «Правила назначения кодов»
///     row is always first and read-only; the user files live on disk under
///     <c>Проекты/&lt;documentKey&gt;/</c>, so a document keeps its own set across sessions. The
///     model context files generated from the models live in the shared <c>Контексты моделей/</c>
///     folder and are attached to the context of any document from the panel on the right. The AI
///     pipeline reads the same store through <see cref="ProjectContextStore.ListFiles" /> and
///     <see cref="ProjectContextStore.ReadFileHead" /> when it assembles the prompt, and the built-in
///     rules are merged by <see cref="ProjectContextComposer" /> before the user files.
/// </summary>
public sealed partial class ProjectContextTabViewModel : StatusViewModelBase
{
    private const string OpenFilter =
        "Текстовые файлы|*.txt;*.md;*.csv;*.json|Все файлы|*.*";

    private readonly ProjectContextStore _store;
    private readonly ModelContextLibraryStore _modelContextLibrary;
    private readonly NotificationService _notify;
    private readonly InputPromptService _input;
    private readonly RevitTaskExecutor _revit;
    private readonly ModelContextService _modelContext;
    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly ILogger<ProjectContextTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    [ObservableProperty] private string _documentKey = string.Empty;
    [ObservableProperty] private ProjectContextFileViewModel? _selectedFile;
    [ObservableProperty] private string _fileContent = string.Empty;
    [ObservableProperty] private bool _isFileSelected;
    [ObservableProperty] private int _userFilesCount;
    [ObservableProperty] private ModelContextLibraryFileViewModel? _selectedModelContext;
    [ObservableProperty] private string _modelContextsFolder = string.Empty;
    [ObservableProperty] private int _modelContextsCount;

    /// <summary>Creates the tab view model with the per-document store and the shared services.</summary>
    public ProjectContextTabViewModel(
        ProjectContextStore store,
        ModelContextLibraryStore modelContexts,
        NotificationService notify,
        InputPromptService input,
        RevitTaskExecutor revit,
        ModelContextService modelContext,
        JsonSettingsStore<AppSettings> settings,
        ILogger<ProjectContextTabViewModel> logger)
    {
        _store = store;
        _modelContextLibrary = modelContexts;
        _notify = notify;
        _input = input;
        _revit = revit;
        _modelContext = modelContext;
        _settings = settings;
        _logger = logger;
    }

    /// <summary>The context rows of the active document: the built-in rules first, then user files.</summary>
    public ObservableCollection<ProjectContextFileViewModel> Files { get; } = new();

    /// <summary>The files of the shared «Контексты моделей» folder, newest first.</summary>
    public ObservableCollection<ModelContextLibraryFileViewModel> ModelContexts { get; } = new();

    /// <summary>Whether the built-in rules row is selected: its content is shown read-only.</summary>
    public bool IsBuiltInSelected => SelectedFile?.IsBuiltIn == true;

    /// <summary>Whether the selected row is a user file that can be edited and deleted.</summary>
    public bool IsFileEditable => IsFileSelected && SelectedFile?.IsBuiltIn != true;

    /// <summary>Whether the empty-state hint is shown: a document is open and only the rules are present.</summary>
    public bool ShowEmptyHint => DocumentKey.Length > 0 && UserFilesCount == 0;

    /// <summary>Whether the shared model context folder is empty: the panel explains how files get there.</summary>
    public bool ShowModelContextsEmptyHint => ModelContextsCount == 0;

    /// <summary>
    ///     Tooltip of the «Сохранить изменения» button: it is disabled for the built-in rules and a
    ///     static tooltip would then mislead the user about an editable file.
    /// </summary>
    public string SaveFileHint => IsBuiltInSelected
        ? "Встроенные правила изменять нельзя — добавьте свой файл контекста, чтобы уточнить правила"
        : "Сохранить правки выбранного файла в библиотеку";

    /// <summary>Tooltip of the «Удалить» button: it is disabled for the built-in rules.</summary>
    public string DeleteFileHint => IsBuiltInSelected
        ? "Встроенные правила по умолчанию нельзя удалить"
        : "Удалить выбранный файл из контекста проекта";

    /// <summary>
    ///     Binds the tab to the active document. A document switch resets the list and the edited
    ///     content, so files of one project are never shown against another. The shared model context
    ///     folder is listed first: it belongs to no document and is useful without one.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;
        ModelContextsFolder = _modelContextLibrary.DirectoryPath;
        ReloadModelContexts();

        var key = DocumentIdentity.Key(uiApplication.ActiveUIDocument?.Document);

        if (key is null || key.Length == 0)
        {
            DocumentKey = string.Empty;
            ClearFiles();
            SetStatus("Откройте документ, чтобы работать с контекстом проекта.", StatusMessageType.Error);
            return;
        }

        var changed = !string.Equals(DocumentKey, key, StringComparison.Ordinal);
        DocumentKey = key;
        if (changed) ClearFiles();

        ReloadFiles();
        SelectFirstRow();

        SetStatus(FilesStatusText(), StatusMessageType.Info);
    }

    [RelayCommand]
    private void RefreshFiles()
    {
        if (!EnsureActiveDocument("обновить список файлов контекста")) return;

        ReloadFiles();
        SelectFirstRow();
        SetStatus(FilesStatusText(), StatusMessageType.Info);
    }

    [RelayCommand]
    private async Task AddFilesAsync()
    {
        if (!EnsureActiveDocument("добавить файлы контекста")) return;

        var dialog = new OpenFileDialog
        {
            Title = "Добавить файлы контекста",
            Filter = OpenFilter,
            Multiselect = true,
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true || dialog.FileNames.Length == 0) return;

        var key = DocumentKey;
        var paths = dialog.FileNames;
        var failures = new List<string>();

        SetStatus("Добавление файлов…", StatusMessageType.Info);

        var added = await Task.Run(() => CopyFiles(key, paths, failures)).ConfigureAwait(true);

        _dispatcher.InvokeIfNeeded(() =>
        {
            ReloadFiles();
            SelectFirstRow();

            if (failures.Count > 0)
            {
                _notify.Error("Не удалось добавить файлы контекста:\n" + string.Join("\n", failures));
                SetStatus($"Добавлено файлов: {added}, с ошибками: {failures.Count}.",
                    StatusMessageType.Error);
                return;
            }

            SetStatus($"Добавлено файлов: {added}.", StatusMessageType.Info);
        });
    }

    [RelayCommand(CanExecute = nameof(CanOpenFile))]
    private async Task OpenFileAsync()
    {
        var file = SelectedFile;
        if (file is null) return;

        await LoadContentAsync(file).ConfigureAwait(true);
    }

    [RelayCommand(CanExecute = nameof(CanSaveFile))]
    private async Task SaveFileAsync()
    {
        // The document is bound first: the window is modeless and may have outlived a document
        // switch, and the file selection belongs to the previous document until reinitialised.
        if (!EnsureActiveDocument("сохранить файл контекста")) return;

        var file = SelectedFile;
        if (file is null) return;

        if (file.IsBuiltIn)
        {
            SetStatus("Встроенные правила изменять нельзя: добавьте свой файл контекста, чтобы уточнить правила.",
                StatusMessageType.Error);
            return;
        }

        var key = DocumentKey;
        var name = file.FileName;
        var content = FileContent ?? string.Empty;

        try
        {
            await Task.Run(() => _store.SaveFile(key, name, content)).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось сохранить файл контекста «{File}»", name);
            _notify.Error($"Не удалось сохранить файл «{name}»: {exception.Message}");
            SetStatus($"Не удалось сохранить файл «{name}».", StatusMessageType.Error);
            return;
        }

        _dispatcher.InvokeIfNeeded(() =>
        {
            file.AddedUtc = DateTime.UtcNow;
            SetStatus($"Файл «{name}» сохранён.", StatusMessageType.Info);
        });
    }

    [RelayCommand(CanExecute = nameof(CanDeleteFile))]
    private async Task DeleteFileAsync()
    {
        // As in Save: bind the document before touching the selected file, otherwise a switched
        // document would delete a same-named file of another project.
        if (!EnsureActiveDocument("удалить файл контекста")) return;

        var file = SelectedFile;
        if (file is null)
        {
            SetStatus("Выберите файл в списке, чтобы удалить его.", StatusMessageType.Error);
            return;
        }

        if (file.IsBuiltIn)
        {
            SetStatus("Встроенные правила удалить нельзя: они участвуют в промпте по умолчанию.",
                StatusMessageType.Error);
            return;
        }

        if (!_input.Confirm($"Удалить файл «{file.FileName}» из контекста проекта?",
                "Удалить файл контекста"))
            return;

        var key = DocumentKey;

        try
        {
            await Task.Run(() => _store.DeleteFile(key, file.FileName)).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось удалить файл контекста «{File}»", file.FileName);
            _notify.Error($"Не удалось удалить файл «{file.FileName}»: {exception.Message}");
            SetStatus($"Не удалось удалить файл «{file.FileName}».", StatusMessageType.Error);
            return;
        }

        _dispatcher.InvokeIfNeeded(() =>
        {
            if (ReferenceEquals(SelectedFile, file)) SelectedFile = null;
            ReloadFiles();
            SelectFirstRow();
            SetStatus($"Файл «{file.FileName}» удалён.", StatusMessageType.Info);
        });
    }

    partial void OnSelectedFileChanged(ProjectContextFileViewModel? value)
    {
        IsFileSelected = value is not null;
        OpenFileCommand.NotifyCanExecuteChanged();
        SaveFileCommand.NotifyCanExecuteChanged();
        DeleteFileCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsBuiltInSelected));
        OnPropertyChanged(nameof(IsFileEditable));
        OnPropertyChanged(nameof(SaveFileHint));
        OnPropertyChanged(nameof(DeleteFileHint));

        // The previous file's text must not stay visible while the new one loads.
        FileContent = string.Empty;

        if (value is null) return;

        _ = LoadContentAsync(value);
    }

    partial void OnDocumentKeyChanged(string value) => OnPropertyChanged(nameof(ShowEmptyHint));

    partial void OnUserFilesCountChanged(int value) => OnPropertyChanged(nameof(ShowEmptyHint));

    private bool CanOpenFile() => SelectedFile is not null;

    private bool CanSaveFile() => IsFileEditable;

    private bool CanDeleteFile() => SelectedFile is { IsBuiltIn: false };

    /// <summary>
    ///     Selects the first row when nothing is selected, so a freshly opened tab shows the
    ///     built-in rules instead of an empty content pane.
    /// </summary>
    private void SelectFirstRow()
    {
        if (SelectedFile is not null || Files.Count == 0) return;

        SelectedFile = Files[0];
    }

    /// <summary>The status line text: the built-in rules are always in the prompt, files only add to them.</summary>
    private string FilesStatusText() => UserFilesCount == 0
        ? "Пользовательских файлов нет: в промпт идут только встроенные правила по умолчанию."
        : $"Файлов контекста: {UserFilesCount}. Встроенные правила по умолчанию участвуют всегда.";

    private async Task LoadContentAsync(ProjectContextFileViewModel file)
    {
        if (file.IsBuiltIn)
        {
            LoadBuiltInContent(file);
            return;
        }

        var key = DocumentKey;
        string content;

        try
        {
            content = await Task.Run(() => _store.ReadFile(key, file.FileName)).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось прочитать файл контекста «{File}»", file.FileName);
            _dispatcher.InvokeIfNeeded(() =>
            {
                if (!ReferenceEquals(SelectedFile, file)) return;

                FileContent = string.Empty;
                _notify.Error($"Не удалось прочитать файл «{file.FileName}»: {exception.Message}");
            });
            return;
        }

        _dispatcher.InvokeIfNeeded(() =>
        {
            if (ReferenceEquals(SelectedFile, file)) FileContent = content;
        });
    }

    /// <summary>
    ///     Shows the built-in rules. The text comes from the embedded resource, not from the disk;
    ///     a missing resource must not become an unobserved exception of the fire-and-forget load.
    /// </summary>
    private void LoadBuiltInContent(ProjectContextFileViewModel file)
    {
        try
        {
            var rules = ProjectContextDefaults.Content;
            _dispatcher.InvokeIfNeeded(() =>
            {
                if (ReferenceEquals(SelectedFile, file)) FileContent = rules;
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Не удалось загрузить встроенные правила контекста");
            _dispatcher.InvokeIfNeeded(() =>
            {
                if (!ReferenceEquals(SelectedFile, file)) return;

                FileContent = string.Empty;
                _notify.Error($"Не удалось загрузить встроенные правила контекста: {exception.Message}");
            });
        }
    }
}
