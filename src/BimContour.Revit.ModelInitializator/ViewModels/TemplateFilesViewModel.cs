using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using BimContour.Revit.ModelInitializator.Core.Conflicts;
using BimContour.Revit.ModelInitializator.Core.Library;
using BimContour.Revit.ModelInitializator.Core.Naming;
using BimContour.Revit.ModelInitializator.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     Represents the data and commands of the template-files tab: lists the .rvt/.rte files from
///     the library's «Файлы-шаблоны» folder and loads everything they contain into the model.
/// </summary>
public sealed partial class TemplateFilesViewModel : ObservableObject
{
    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly ProjectBrowserSource _browser;
    private readonly TemplateFileStore _store;
    private readonly ConflictDialogService _conflicts;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly NotificationService _notify;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly NameConflict _nameConflict = new NameConflict();
    private readonly List<TemplateFileItemViewModel> _allFiles = new();

    private Document? _document;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private int _itemCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHintVisible))]
    private string _hintText = string.Empty;

    public ObservableCollection<TemplateFileItemViewModel> Items { get; } = new();

    public bool IsHintVisible => HintText.Length > 0;

    public TemplateFilesViewModel(
        JsonSettingsStore<AppSettings> settings,
        ProjectBrowserSource browser,
        TemplateFileStore store,
        ConflictDialogService conflicts,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        NotificationService notify)
    {
        _settings = settings;
        _browser = browser;
        _store = store;
        _conflicts = conflicts;
        _revit = revit;
        _progress = progress;
        _notify = notify;
    }

    /// <summary>
    ///     Binds the view model to the active document and reloads the file list.
    /// </summary>
    public void Initialize(Document document)
    {
        _document = document;
        Refresh();
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    [RelayCommand]
    private void Refresh()
    {
        if (_document is null) return;

        _allFiles.Clear();

        var libraryPath = _settings.Load().LibraryPath;
        if (string.IsNullOrWhiteSpace(libraryPath))
        {
            HintText = "Путь к библиотеке эталонов не задан. Укажите его на вкладке «Настройки».";
            ApplyFilter();
            return;
        }

        HintText = string.Empty;
        try
        {
            var files = _store.List(libraryPath);
            _allFiles.AddRange(files.Select(file => new TemplateFileItemViewModel(file)));
        }
        catch (Exception exception)
        {
            HintText = $"Не удалось прочитать папку «Файлы-шаблоны»: {exception.Message}";
        }

        if (_allFiles.Count == 0 && HintText.Length == 0)
            HintText = $"Папка «{LibraryLayout.TemplateFilesDirectory}» в библиотеке пуста. Положите в неё файлы .rvt или .rte и нажмите «Обновить».";
        ApplyFilter();
    }

    [RelayCommand]
    private void OpenFolder()
    {
        var libraryPath = _settings.Load().LibraryPath;
        if (string.IsNullOrWhiteSpace(libraryPath))
        {
            _notify.Error("Не задан путь к библиотеке эталонов. Укажите его на вкладке «Настройки».");
            return;
        }

        try
        {
            var directory = TemplateFileStore.DirectoryOf(libraryPath);
            Directory.CreateDirectory(directory);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            _notify.Error($"Не удалось открыть папку: {exception.Message}");
        }

        Refresh();
    }

    [RelayCommand]
    private void Load()
    {
        if (_document is null) return;

        var selected = Items.Where(item => item.IsSelected).ToList();
        if (selected.Count == 0)
        {
            _notify.Info("Не выбран ни один файл.");
            return;
        }

        var libraryPath = _settings.Load().LibraryPath;
        if (string.IsNullOrWhiteSpace(libraryPath))
        {
            _notify.Error("Не задан путь к библиотеке эталонов. Укажите его на вкладке «Настройки».");
            return;
        }

        var document = _document;
        _progress.Show("Загрузка файлов-шаблонов", ProgressOwnerHandle);
        _revit.Post(() => ReadFiles(document, selected));
    }

    /// <summary>
    ///     Phase 1 (Revit thread): opens every selected file, reads its loadable elements and the
    ///     model's existing names, then hands the result to the UI thread for conflict resolution.
    /// </summary>
    private void ReadFiles(Document document, IReadOnlyList<TemplateFileItemViewModel> selected)
    {
        try
        {
            var existing = _browser.ExistingNames(document);
            var contents = new List<FileContents>();
            var readErrors = new List<string>();
            foreach (var file in selected)
            {
                try
                {
                    contents.Add(new FileContents(file, _store.Read(document, file.FilePath)));
                }
                catch (Exception exception)
                {
                    readErrors.Add($"Не удалось прочитать файл «{file.Name}»: {exception.Message}");
                }
            }

            // BeginInvoke queues the work outside the Revit API context: conflict prompts are modal
            // dialogs and must not run while the external event handler is on the stack.
            _dispatcher.BeginInvoke(() => ResolveConflicts(document, contents, existing, readErrors));
        }
        catch (Exception exception)
        {
            _dispatcher.BeginInvoke(() => Fail($"Не удалось прочитать файлы: {exception.Message}"));
        }
    }

    /// <summary>
    ///     Resolves the name conflicts on the UI thread, then posts the load back to the Revit thread.
    /// </summary>
    private void ResolveConflicts(
        Document document,
        IReadOnlyList<FileContents> contents,
        IReadOnlyCollection<string> existing,
        IReadOnlyList<string> readErrors)
    {
        try
        {
            // The progress window must not cover the conflict dialogs.
            _progress.Close();

            var notes = new List<string>(readErrors);
            var workingNames = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
            var toLoad = new List<FileLoadPlan>();

            foreach (var file in contents)
            {
                var decisions = new List<TemplateFileElementDecision>();
                foreach (var element in file.Elements)
                {
                    var name = RevitName.Sanitize(element.Name, FallbackFor(element.Kind));
                    if (!string.Equals(name, element.Name, StringComparison.Ordinal))
                        notes.Add($"Имя «{element.Name}» приведено к «{name}».");

                    var (resolved, overwrite) = NameConflictResolver.Resolve(_conflicts, _nameConflict, name, workingNames);
                    if (resolved is null) continue;
                    workingNames.Add(resolved);
                    decisions.Add(new TemplateFileElementDecision(element, resolved, overwrite));
                }

                if (decisions.Count > 0)
                    toLoad.Add(new FileLoadPlan(file.Item, decisions));
            }

            if (toLoad.Count == 0)
            {
                if (readErrors.Count > 0) _notify.Error(string.Join(Environment.NewLine, readErrors));
                else _notify.Info("Ничего не загружено.");
                return;
            }

            _progress.Show("Загрузка файлов-шаблонов", ProgressOwnerHandle);
            _revit.Post(() => LoadFiles(document, toLoad, notes));
        }
        catch (Exception exception)
        {
            _progress.Close();
            _notify.Error($"Не удалось загрузить файлы: {exception.Message}");
        }
    }

    /// <summary>
    ///     Phase 2 (Revit thread): loads the resolved files, reporting each to the progress window.
    /// </summary>
    private void LoadFiles(
        Document document,
        IReadOnlyList<FileLoadPlan> toLoad,
        IReadOnlyList<string> notes)
    {
        string message;
        var isError = false;
        try
        {
            var log = new StringBuilder();
            foreach (var note in notes) log.AppendLine(note);

            var loaded = 0;
            for (var i = 0; i < toLoad.Count; i++)
            {
                var plan = toLoad[i];
                try
                {
                    log.AppendLine($"Файл «{plan.File.Name}»:");
                    foreach (var line in _store.Load(document, plan.File.FilePath, plan.Decisions))
                        log.AppendLine(line);
                    loaded++;
                }
                catch (Exception exception)
                {
                    isError = true;
                    log.AppendLine($"Не удалось загрузить файл «{plan.File.Name}»: {exception.Message}");
                }

                _progress.Report(new ProgressReport($"«{plan.File.Name}»…", i + 1, toLoad.Count));
            }

            log.Append($"Загружено файлов: {loaded}.");
            message = log.ToString();
        }
        catch (Exception exception)
        {
            isError = true;
            message = $"Не удалось загрузить файлы: {exception.Message}";
        }
        finally
        {
            // The progress window must not cover the result notification.
            _progress.Close();
        }

        if (isError) _notify.Error(message);
        else _notify.Info(message);
    }

    private void Fail(string message)
    {
        try
        {
            _progress.Close();
            _notify.Error(message);
        }
        catch
        {
            // The window may have been closed while the queue was draining.
        }
    }

    /// <summary>
    ///     Selects or clears every visible file row.
    /// </summary>
    public void SelectAll(bool isSelected)
    {
        foreach (var item in Items)
            item.IsSelected = isSelected;
    }

    /// <summary>
    ///     The default name used when sanitizing leaves nothing meaningful, per element kind.
    /// </summary>
    private static string FallbackFor(TemplateFileElementKind kind) => kind switch
    {
        TemplateFileElementKind.Schedule => "Спецификация",
        TemplateFileElementKind.Template => "Шаблон",
        _ => "Вид"
    };

    /// <summary>
    ///     The Revit main window handle — Revit is the process hosting the plugin.
    /// </summary>
    private static IntPtr ProgressOwnerHandle => Process.GetCurrentProcess().MainWindowHandle;

    private void ApplyFilter()
    {
        Items.Clear();

        var filter = (SearchText ?? string.Empty).Trim();
        foreach (var file in _allFiles)
            if (filter.Length == 0 || file.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                Items.Add(file);

        ItemCount = Items.Count;
    }

    private sealed class FileContents
    {
        public FileContents(TemplateFileItemViewModel item, IReadOnlyList<TemplateFileElement> elements)
        {
            Item = item;
            Elements = elements;
        }

        public TemplateFileItemViewModel Item { get; }

        public IReadOnlyList<TemplateFileElement> Elements { get; }
    }

    private sealed class FileLoadPlan
    {
        public FileLoadPlan(TemplateFileItemViewModel file, IReadOnlyList<TemplateFileElementDecision> decisions)
        {
            File = file;
            Decisions = decisions;
        }

        public TemplateFileItemViewModel File { get; }

        public IReadOnlyList<TemplateFileElementDecision> Decisions { get; }
    }
}
