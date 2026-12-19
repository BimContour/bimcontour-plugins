using System.Collections.ObjectModel;
using System.Text;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using BimContour.Revit.ModelInitializator.Core.Conflicts;
using BimContour.Revit.ModelInitializator.Core.Library;
using BimContour.Revit.ModelInitializator.Core.Naming;
using BimContour.Revit.ModelInitializator.Core.Serialization;
using BimContour.Revit.ModelInitializator.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using CoreDefs = BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     Shared base for the reference-library tabs («Виды» / «Спецификации»): reads the library,
///     builds its folder tree, and exposes the reference and folder commands. Type-specific loading
///     and update-from-active behaviour is provided by the derived view models.
/// </summary>
public abstract partial class LibraryViewModel : ObservableObject
{
    protected readonly JsonSettingsStore<AppSettings> _settings;
    protected readonly TemplateSerializer _serializer;
    protected readonly ProjectBrowserSource _browser;
    protected readonly ConflictDialogService _conflicts;
    protected readonly NativeTemplateStore _native;
    protected readonly RevitTaskExecutor _revit;
    protected readonly ProgressWindowService _progress;
    protected readonly NotificationService _notify;
    protected readonly LibraryEvents _libraryEvents;
    protected readonly InputPromptService _input;
    protected readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    protected readonly NameConflict _nameConflict = new NameConflict();
    protected readonly HashSet<string> _existingNames = new(StringComparer.OrdinalIgnoreCase);

    protected Document? _document;

    private readonly List<LibraryItemViewModel> _allItems = new();
    private readonly Dictionary<CoreDefs.TemplateKind, IReadOnlyList<string>> _folders = new();
    private readonly LibraryFolderService _folderService;
    private string? _libraryPath;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private int _itemCount;

    public ObservableCollection<LibraryNodeViewModel> Roots { get; } = new();

    protected LibraryViewModel(
        JsonSettingsStore<AppSettings> settings,
        TemplateSerializer serializer,
        ProjectBrowserSource browser,
        ConflictDialogService conflicts,
        NativeTemplateStore native,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        NotificationService notify,
        LibraryEvents libraryEvents,
        InputPromptService input)
    {
        _settings = settings;
        _serializer = serializer;
        _browser = browser;
        _conflicts = conflicts;
        _native = native;
        _revit = revit;
        _progress = progress;
        _notify = notify;
        _libraryEvents = libraryEvents;
        _input = input;
        _folderService = new LibraryFolderService(native, notify, libraryEvents, input);
        _libraryEvents.Changed += Refresh;
    }

    /// <summary>
    ///     The kinds this tab shows, in display order.
    /// </summary>
    protected abstract IReadOnlyList<CoreDefs.TemplateKind> Kinds { get; }

    /// <summary>
    ///     The kind a legacy JSON template must have to be listed on this tab. Legacy storage only
    ///     ever held views and schedules; view templates exist exclusively as native .rvt files.
    /// </summary>
    protected abstract CoreDefs.TemplateKind LegacyKind { get; }

    /// <summary>
    ///     Message shown when no reference is selected.
    /// </summary>
    protected abstract string EmptySelectionMessage { get; }

    /// <summary>
    ///     Singular noun for log lines (e.g. «вид» / «спецификация»).
    /// </summary>
    protected abstract string ItemName { get; }

    /// <summary>
    ///     Plural noun for log lines (e.g. «видов» / «спецификаций»).
    /// </summary>
    protected abstract string ItemNamePlural { get; }

    /// <summary>
    ///     Binds the view model to the active document and reloads the library.
    /// </summary>
    public void Initialize(Document document)
    {
        _document = document;
        _existingNames.Clear();
        _existingNames.UnionWith(_browser.ExistingNames(document));
        Refresh();
    }

    /// <summary>
    ///     Makes the given reference the only selected one, unless it is already selected.
    /// </summary>
    public void SelectOnly(LibraryItemViewModel item)
    {
        if (item.IsSelected) return;

        foreach (var candidate in _allItems)
            candidate.IsSelected = false;
        item.IsSelected = true;
    }

    protected IEnumerable<LibraryItemViewModel> SelectedLeaves()
        => _allItems.Where(item => item.IsSelected);

    partial void OnSearchTextChanged(string value) => RebuildTree();

    [RelayCommand]
    private void Refresh()
    {
        _allItems.Clear();
        Roots.Clear();
        _folders.Clear();

        var path = _settings.Load().LibraryPath;
        if (string.IsNullOrWhiteSpace(path) || _document is null) return;

        _libraryPath = path;
        _native.EnsureLibraryLayout(path);

        foreach (var item in ReadLibrary(path, _document))
            _allItems.Add(item);

        foreach (var item in _allItems)
            item.IsInModel = _existingNames.Contains(RevitName.Sanitize(item.Name, FallbackFor(item.Kind)));

        foreach (var kind in Kinds)
            _folders[kind] = _native.ListFolders(path, kind);

        RebuildTree();
    }

    [RelayCommand]
    private void Load()
    {
        if (_document is null) return;

        var selected = SelectedLeaves().ToList();
        if (selected.Count == 0)
        {
            _notify.Info(EmptySelectionMessage);
            return;
        }

        var document = _document;

        // Resolve names on the UI thread — conflict prompts are modal dialogs and must not run on
        // the Revit thread. A working copy of the existing names keeps the same conflict from being
        // asked twice within one batch. Revit rejects some characters in names, so the library name
        // is sanitized before the conflict check; the library item itself keeps its original name.
        var workingNames = new HashSet<string>(_existingNames, StringComparer.OrdinalIgnoreCase);
        var notes = new List<string>();
        var toLoad = new List<(LibraryItemViewModel Item, string Name, bool Overwrite)>();
        foreach (var item in selected)
        {
            var name = RevitName.Sanitize(item.Name, FallbackFor(item.Kind));
            if (!string.Equals(name, item.Name, StringComparison.Ordinal))
                notes.Add($"Имя эталона «{item.Name}» приведено к «{name}».");

            var (resolvedName, overwrite) = ResolveName(name, workingNames);
            if (resolvedName is null) continue;
            workingNames.Add(resolvedName);
            toLoad.Add((item, resolvedName, overwrite));
        }

        if (toLoad.Count == 0) return;

        _progress.Show("Загрузка эталонов", ProgressOwnerHandle);
        _revit.Post(() => LoadBatch(document, toLoad, notes));
    }

    /// <summary>
    ///     Loads the resolved references on the Revit thread, reporting each step to the progress
    ///     window. The window is closed in <see langword="finally" /> so an unexpected failure cannot
    ///     leave it on screen.
    /// </summary>
    private void LoadBatch(
        Document document,
        IReadOnlyList<(LibraryItemViewModel Item, string Name, bool Overwrite)> toLoad,
        IReadOnlyCollection<string> notes)
    {
        string message;
        var hasError = false;
        try
        {
            var log = new StringBuilder();
            foreach (var note in notes) log.AppendLine(note);

            var loaded = 0;
            for (var i = 0; i < toLoad.Count; i++)
            {
                var (item, name, overwrite) = toLoad[i];
                try
                {
                    LoadOne(document, item, name, overwrite, log);
                    _existingNames.Add(name);
                    item.IsInModel = true;
                    loaded++;
                }
                catch (Exception exception)
                {
                    hasError = true;
                    log.AppendLine($"Не удалось загрузить {ItemName} «{name}»: {exception.Message}");
                }

                _progress.Report(new ProgressReport($"«{name}»…", i + 1, toLoad.Count));
            }

            log.Append($"Загружено {ItemNamePlural}: {loaded}.");
            message = log.ToString();
        }
        catch (Exception exception)
        {
            hasError = true;
            message = $"Не удалось загрузить {ItemNamePlural}: {exception.Message}";
        }
        finally
        {
            // The progress window must not cover the result notification.
            _progress.Close();
        }

        if (hasError) _notify.Error(message);
        else _notify.Info(message);
    }

    [RelayCommand]
    private void UpdateFromActive()
    {
        if (_document is null) return;

        var selected = SelectedLeaves().ToList();
        if (selected.Count != 1)
        {
            _notify.Info("Выберите один эталон для обновления.");
            return;
        }

        var item = selected[0];
        if (!item.IsNative)
        {
            _notify.Info("Обновление доступно только для эталонов .rvt.");
            return;
        }

        var document = _document;
        _revit.Post(() =>
        {
            var active = document.ActiveView;
            if (active is null) return;

            try
            {
                if (!OverwriteActive(document, active, item)) return;
            }
            catch (Exception exception)
            {
                _notify.Error($"Не удалось обновить эталон «{item.Name}»: {exception.Message}");
                return;
            }

            _notify.Info($"Эталон «{item.Name}» обновлён по активному виду «{active.Name}».");
            _dispatcher.Invoke(_libraryEvents.RaiseChanged);
        });
    }

    [RelayCommand]
    private void Delete()
    {
        var path = _settings.Load().LibraryPath;
        if (string.IsNullOrWhiteSpace(path)) return;

        var selected = SelectedLeaves().ToList();
        if (selected.Count == 0)
        {
            _notify.Info(EmptySelectionMessage);
            return;
        }

        var library = new TemplateLibrary(path, _serializer);
        var deleted = 0;
        foreach (var item in selected)
        {
            if (item.IsNative)
                _native.Delete(item.FilePath);
            else
                library.Delete(item.FilePath);
            deleted++;
        }

        _notify.Info($"Удалено эталонов: {deleted}.");
        _libraryEvents.RaiseChanged();
    }

    [RelayCommand]
    private void Rename()
    {
        if (_document is null) return;

        var selected = SelectedLeaves().ToList();
        if (selected.Count != 1)
        {
            _notify.Info("Выберите один эталон для переименования.");
            return;
        }

        var item = selected[0];
        if (!item.IsNative)
        {
            _notify.Info("Переименование доступно только для эталонов .rvt.");
            return;
        }

        var newName = _input.Prompt("Переименовать эталон", "Новое имя:", item.Name);
        if (newName is null || newName.Trim().Length == 0 || string.Equals(newName, item.Name, StringComparison.Ordinal))
            return;

        try
        {
            _native.Rename(item.FilePath, newName);
        }
        catch (Exception exception)
        {
            _notify.Error($"Не удалось переименовать «{item.Name}»: {exception.Message}");
            return;
        }

        _libraryEvents.RaiseChanged();
        _notify.Info($"Эталон «{item.Name}» переименован в «{newName}».");
    }

    [RelayCommand]
    private void CreateFolder(LibraryNodeViewModel? folder)
    {
        if (_libraryPath is null) return;

        var createdPath = _folderService.CreateFolder(folder);
        if (createdPath is null) return;

        _libraryEvents.RaiseChanged();

        var node = FindFolderNode(createdPath);
        if (node is null) return;

        node.EditText = node.Name;
        node.IsEditing = true;
    }

    [RelayCommand]
    private void CommitFolderEdit(LibraryNodeViewModel? folder)
    {
        if (folder is not { IsFolder: true, IsEditing: true } || folder.FolderPath is not { Length: > 0 } path)
            return;

        var newName = (folder.EditText ?? string.Empty).Trim();
        if (newName.Length == 0 || string.Equals(newName, folder.Name, StringComparison.OrdinalIgnoreCase))
        {
            folder.IsEditing = false;
            return;
        }

        try
        {
            _native.RenameFolder(path, newName);
        }
        catch (Exception exception)
        {
            // Leave the edit mode before notifying: the modal notification would fire
            // LostKeyboardFocus and commit the same name again.
            folder.IsEditing = false;
            _notify.Error($"Не удалось переименовать папку «{folder.Name}»: {exception.Message}");
            return;
        }

        folder.IsEditing = false;
        _libraryEvents.RaiseChanged();
    }

    [RelayCommand]
    private void CancelFolderEdit(LibraryNodeViewModel? folder)
    {
        if (folder is not { IsEditing: true }) return;

        folder.IsEditing = false;
    }

    [RelayCommand]
    private void RenameFolder(LibraryNodeViewModel? folder) => _folderService.RenameFolder(folder);

    [RelayCommand]
    private void DeleteFolder(LibraryNodeViewModel? folder) => _folderService.DeleteFolder(folder);

    /// <summary>
    ///     Whether the dragged node may be dropped onto the target folder: same reference kind, never
    ///     a root folder as the source, and never a folder into itself or its own subtree.
    /// </summary>
    public bool CanMoveNode(LibraryNodeViewModel? source, LibraryNodeViewModel? target)
    {
        if (source is null || target is not { IsFolder: true }) return false;
        if (source.IsFolder && (source.IsRoot || source.FolderPath is not { Length: > 0 })) return false;
        if (_libraryPath is null || target.FolderPath is not { Length: > 0 } targetPath) return false;

        if (source.IsFolder)
            return LibraryMove.CanMoveFolder(source.FolderPath!, targetPath, _libraryPath);

        return source.Item is { IsNative: true } item && LibraryMove.CanMoveFile(item.FilePath, targetPath, _libraryPath);
    }

    /// <summary>
    ///     Moves the dragged reference or non-root folder into the target folder.
    /// </summary>
    public void MoveNodeToFolder(LibraryNodeViewModel? source, LibraryNodeViewModel? target)
    {
        if (!CanMoveNode(source, target)) return;
        _folderService.MoveToFolder(source, target, _libraryPath);
    }

    /// <summary>
    ///     Moves the reference into the folder picked from its «Переместить в папку» menu; the
    ///     «Новая папка…» entry creates a folder under the kind's root and moves the reference there.
    /// </summary>
    public void MoveLeafToFolder(LibraryNodeViewModel node, FolderMoveOption option)
    {
        if (_libraryPath is null) return;

        if (option.IsCreateNew)
            _folderService.MoveLeafToNewFolder(node, _libraryPath);
        else
            _folderService.MoveLeafTo(node, option.RelativePath ?? string.Empty, _libraryPath);
    }

    /// <summary>
    ///     Reads the flat list of references for this tab. Native (.rvt) references are the current
    ///     storage and take precedence over legacy JSON templates; a seen-set keeps the list free of
    ///     duplicates coming from several kind directories or from the same reference stored both as
    ///     JSON and as .rvt.
    /// </summary>
    protected virtual IEnumerable<LibraryItemViewModel> ReadLibrary(string path, Document document)
    {
        var items = new List<LibraryItemViewModel>();

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in _native.List(path))
        {
            if (Kinds.Contains(item.Kind) && seen.Add(item.Name))
                items.Add(new LibraryItemViewModel(item.FilePath, item.Name, item.Kind, item.Folder));
        }

        var library = new TemplateLibrary(path, _serializer);
        foreach (var item in library.LoadAll())
        {
            if (item.Template.Kind == LegacyKind && seen.Add(item.Template.Name))
                items.Add(new LibraryItemViewModel(item));
        }

        return items;
    }

    /// <summary>
    ///     Loads a single reference into the document and appends its success line to the log. When
    ///     <paramref name="overwrite" /> is set, the existing views with the resolved name are
    ///     replaced inside the load transaction, so a failure leaves them untouched.
    /// </summary>
    protected abstract void LoadOne(
        Document document,
        LibraryItemViewModel item,
        string name,
        bool overwrite,
        StringBuilder log);

    /// <summary>
    ///     Deletes the views an overwrite of the given kind would replace. Must be called inside the
    ///     caller's load transaction, so a failed build rolls the deletion back as well.
    /// </summary>
    protected static void DeleteExisting(Document document, string name, CoreDefs.TemplateKind kind)
    {
        var ids = ExistingViewFinder.Find(document, name, kind);
        if (ids.Count > 0) document.Delete(ids);
    }

    /// <summary>
    ///     The default name used when sanitizing leaves nothing meaningful, per reference kind.
    /// </summary>
    private static string FallbackFor(CoreDefs.TemplateKind kind) => kind switch
    {
        CoreDefs.TemplateKind.Schedule => "Спецификация",
        CoreDefs.TemplateKind.ViewTemplate => "Шаблон",
        _ => "Вид"
    };

    /// <summary>
    ///     The Revit main window handle — Revit is the process hosting the plugin.
    /// </summary>
    private static IntPtr ProgressOwnerHandle => System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;

    /// <summary>
    ///     Overwrites the reference from the active view; returns false when there is nothing to update.
    /// </summary>
    protected abstract bool OverwriteActive(Document document, View active, LibraryItemViewModel item);

    private (string? Name, bool Overwrite) ResolveName(string name, IReadOnlyCollection<string> existing)
        => NameConflictResolver.Resolve(_conflicts, _nameConflict, name, existing);

    private LibraryNodeViewModel? FindFolderNode(string path) => FindFolderNode(Roots, path);

    private static LibraryNodeViewModel? FindFolderNode(IEnumerable<LibraryNodeViewModel> nodes, string path)
    {
        foreach (var node in nodes)
        {
            if (node.FolderPath is { Length: > 0 } folderPath
                && string.Equals(folderPath, path, StringComparison.OrdinalIgnoreCase))
                return node;

            var found = FindFolderNode(node.Children, path);
            if (found is not null) return found;
        }

        return null;
    }

    private void RebuildTree()
    {
        var leafCount = LibraryTreeBuilder.RebuildTree(
            Roots, Kinds, _allItems, _folders, _libraryPath, SearchText, this);
        if (leafCount.HasValue) ItemCount = leafCount.Value;
    }
}
