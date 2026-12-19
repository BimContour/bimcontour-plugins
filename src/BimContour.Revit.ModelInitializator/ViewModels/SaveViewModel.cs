using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text;
using System.Windows.Threading;
using BimContour.Revit.ModelInitializator.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     Represents the data and commands of the save tab.
/// </summary>
public sealed partial class SaveViewModel : ObservableObject
{
    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly ProjectBrowserSource _browser;
    private readonly NativeTemplateStore _native;
    private readonly RevitTaskExecutor _revit;
    private readonly NotificationService _notify;
    private readonly LibraryEvents _libraryEvents;
    private readonly Dispatcher _dispatcher;

    private Document? _document;
    private IReadOnlyList<BrowserItem> _allItems = Array.Empty<BrowserItem>();
    private readonly HashSet<ElementId> _checkedIds = new();

    public ObservableCollection<BrowserNodeViewModel> Roots { get; } = new();

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private int _selectedCount;

    public SaveViewModel(
        JsonSettingsStore<AppSettings> settings,
        ProjectBrowserSource browser,
        NativeTemplateStore native,
        RevitTaskExecutor revit,
        NotificationService notify,
        LibraryEvents libraryEvents)
    {
        _settings = settings;
        _browser = browser;
        _native = native;
        _revit = revit;
        _notify = notify;
        _libraryEvents = libraryEvents;
        _dispatcher = Dispatcher.CurrentDispatcher;
    }

    /// <summary>
    ///     Binds the view model to the active document and reloads its views.
    /// </summary>
    public void Initialize(Document document)
    {
        _document = document;
        Reload(document);
    }

    partial void OnSearchTextChanged(string value)
    {
        SnapshotChecked();
        ApplyFilter();
    }

    [RelayCommand]
    private void Refresh()
    {
        if (_document is null) return;

        var document = _document;
        _revit.Post(() => Reload(document));
    }

    [RelayCommand]
    private void SaveSelected()
    {
        if (_document is null) return;

        var libraryPath = _settings.Load().LibraryPath;
        if (string.IsNullOrWhiteSpace(libraryPath))
        {
            _notify.Error("Не задан путь к библиотеке эталонов. Укажите его на вкладке «Настройки».");
            return;
        }

        var checkedIds = CheckedLeaves(Roots).Select(node => node.Id).ToList();
        if (checkedIds.Count == 0)
        {
            _notify.Info("Не выбрано ни одного вида или спецификации.");
            return;
        }

        var document = _document;
        _revit.Post(() =>
        {
            _native.EnsureLibraryLayout(libraryPath);

            // Several views may reference one view template, and the template is the unit actually
            // stored. De-duplicate by template id so the same reference is not written repeatedly.
            var seen = new HashSet<ElementId>();
            var toSave = new List<ElementId>();
            foreach (var id in checkedIds)
            {
                var element = id.ToElement(document);
                var key = element is View { IsTemplate: false } view
                          && view is not ViewSchedule
                          && view.ViewTemplateId != ElementId.InvalidElementId
                    ? view.ViewTemplateId
                    : id;

                if (seen.Add(key))
                    toSave.Add(id);
            }

            var log = new StringBuilder();
            var hasError = false;
            var saved = 0;
            foreach (var id in toSave)
            {
                try
                {
                    if (SaveElement(document, id, libraryPath, out var skipReason))
                    {
                        saved++;
                        log.AppendLine($"Сохранено: «{id.ToElement(document)?.Name ?? id.ToString()}».");
                    }
                    else if (skipReason is not null)
                    {
                        log.AppendLine(skipReason);
                    }
                }
                catch (Exception exception)
                {
                    hasError = true;
                    log.AppendLine($"Не удалось сохранить «{id.ToElement(document)?.Name ?? id.ToString()}»: {exception.Message}");
                }
            }

            log.Append($"Сохранено эталонов: {saved}.");
            if (hasError) _notify.Error(log.ToString());
            else _notify.Info(log.ToString());

            Reload(document);
            _dispatcher.Invoke(_libraryEvents.RaiseChanged);
        });
    }

    [RelayCommand]
    private void SaveActive()
    {
        if (_document is null) return;

        var libraryPath = _settings.Load().LibraryPath;
        if (string.IsNullOrWhiteSpace(libraryPath))
        {
            _notify.Error("Не задан путь к библиотеке эталонов. Укажите его на вкладке «Настройки».");
            return;
        }

        var document = _document;
        _revit.Post(() =>
        {
            _native.EnsureLibraryLayout(libraryPath);

            if (document.ActiveView is null) return;

            var name = document.ActiveView.Name;
            try
            {
                if (SaveElement(document, document.ActiveView.Id, libraryPath, out var skipReason))
                    _notify.Info($"Сохранён активный вид: «{name}».");
                else if (skipReason is not null)
                    _notify.Info(skipReason);
            }
            catch (Exception exception)
            {
                _notify.Error($"Не удалось сохранить активный вид: {exception.Message}");
            }

            Reload(document);
            _dispatcher.Invoke(_libraryEvents.RaiseChanged);
        });
    }

    private static IEnumerable<BrowserNodeViewModel> CheckedLeaves(IEnumerable<BrowserNodeViewModel> nodes)
    {
        foreach (var node in nodes)
        {
            if (node.IsFolder)
            {
                foreach (var leaf in CheckedLeaves(node.Children)) yield return leaf;
            }
            else if (node.IsChecked)
            {
                yield return node;
            }
        }
    }

    private BrowserNodeViewModel NewLeaf(string name, ElementId id)
    {
        var leaf = new BrowserNodeViewModel(name, id);
        leaf.PropertyChanged += OnLeafPropertyChanged;
        return leaf;
    }

    private void OnLeafPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BrowserNodeViewModel.IsChecked))
            SelectedCount = CheckedLeaves(Roots).Count();
    }

    private void SnapshotChecked()
    {
        _checkedIds.Clear();
        foreach (var leaf in CheckedLeaves(Roots))
            _checkedIds.Add(leaf.Id);
    }

    /// <summary>
    ///     Reads the project browser on the Revit thread, then applies the result to the tree on the
    ///     UI thread — for a modeless window those are different threads.
    /// </summary>
    private void Reload(Document document)
    {
        var items = _browser.ReadAll(document);
        _dispatcher.Invoke(() => ApplyItems(items));
    }

    private void ApplyItems(IReadOnlyList<BrowserItem> items)
    {
        _allItems = items;
        _checkedIds.Clear();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        Roots.Clear();

        var filter = (SearchText ?? string.Empty).Trim();
        IEnumerable<BrowserItem> items = filter.Length == 0
            ? _allItems
            : _allItems.Where(item => item.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);

        var viewsRoot = new BrowserNodeViewModel("Виды");
        foreach (var group in items.Where(item => !item.IsSchedule).GroupBy(item => item.Group).OrderBy(group => group.Key))
        {
            var folder = new BrowserNodeViewModel(group.Key);
            foreach (var item in group.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
                folder.Children.Add(NewLeaf(item.Name, item.Id));

            if (folder.Children.Count > 0) viewsRoot.Children.Add(folder);
        }

        var schedulesRoot = new BrowserNodeViewModel("Спецификации");
        foreach (var item in items.Where(item => item.IsSchedule).OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
            schedulesRoot.Children.Add(NewLeaf(item.Name, item.Id));

        if (filter.Length == 0 || viewsRoot.Children.Count > 0) Roots.Add(viewsRoot);
        if (filter.Length == 0 || schedulesRoot.Children.Count > 0) Roots.Add(schedulesRoot);

        foreach (var leaf in CheckedLeaves(Roots))
            leaf.IsChecked = _checkedIds.Contains(leaf.Id);

        SelectedCount = CheckedLeaves(Roots).Count();
    }

    private bool SaveElement(Document document, ElementId viewId, string libraryPath, out string? skipReason)
    {
        skipReason = null;
        var element = viewId.ToElement(document);

        if (element is ViewSchedule)
        {
            _native.Save(document, viewId, libraryPath);
            return true;
        }

        if (element is View view && !view.IsTemplate)
        {
            // Views (regular and 2D drafting) are stored as their view template plus filters,
            // because CopyElements cannot transfer view elements.
            if (_native.SaveViewTemplate(document, viewId, libraryPath))
                return true;

            skipReason = $"У вида «{view.Name}» нет шаблона — сохранить нечего.";
            return false;
        }

        return false;
    }
}
