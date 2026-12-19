using System.Collections.ObjectModel;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Import;
using BimContour.Revit.AssignerClass.Core.Library;
using BimContour.Revit.AssignerClass.Core.Uniformat;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     Represents the «Справочники» and «Коды» tabs: the saved code sets of the library, the
///     editable rows of the set being edited, the code tree and the working set the later tabs work
///     with.
/// </summary>
public sealed partial class CodesLibraryTabViewModel : StatusViewModelBase
{
    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly CodeLibraryStore _store;
    private readonly RevitClassifierStore _classifiers;
    private readonly ClassifierWorkbookReader _tableReader;
    private readonly WorkingSetService _workingSet;
    private readonly UniformatCatalog _uniformat;
    private readonly NotificationService _notify;
    private readonly InputPromptService _input;
    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<CodesLibraryTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DocumentIdentityTracker _document = new();

    private UIApplication? _uiApplication;

    [ObservableProperty] private string? _selectedLibraryName;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private int _codeCount;
    [ObservableProperty] private int _selectedCount;
    [ObservableProperty] private string _selectAllText = "Отметить все";

    /// <summary>Creates the tab view model with the library and working-set services.</summary>
    public CodesLibraryTabViewModel(
        JsonSettingsStore<AppSettings> settings,
        CodeLibraryStore store,
        RevitClassifierStore classifiers,
        ClassifierWorkbookReader tableReader,
        WorkingSetService workingSet,
        UniformatCatalog uniformat,
        NotificationService notify,
        InputPromptService input,
        RevitTaskExecutor revit,
        ILogger<CodesLibraryTabViewModel> logger)
    {
        _settings = settings;
        _store = store;
        _classifiers = classifiers;
        _tableReader = tableReader;
        _workingSet = workingSet;
        _uniformat = uniformat;
        _notify = notify;
        _input = input;
        _revit = revit;
        _logger = logger;

        EditRows.CollectionChanged += OnEditRowsChanged;
    }

    /// <summary>The names of the saved code sets, sorted.</summary>
    public ObservableCollection<string> LibraryNames { get; } = new();

    /// <summary>The tree of the loaded, imported or pulled code set.</summary>
    public ObservableCollection<CodeTreeNodeViewModel> Roots { get; } = new();

    /// <summary>
    ///     Binds the tab to the active document and refreshes the library list. A new document
    ///     starts with an empty editor and tree; reopening the window on the same document keeps
    ///     them, so the unsaved rows are not lost.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;

        if (_document.HasChanged(uiApplication.ActiveUIDocument?.Document))
        {
            ClearTree();
            SearchText = string.Empty;
        }

        RefreshLibrary();

        SetStatus(_entries.Count == 0
                ? "Выберите заготовку или загрузите коды из активного документа."
                : $"В редакторе {EditRows.Count} строк{(IsDirty ? " — есть несохранённые изменения" : string.Empty)}.",
            StatusMessageType.Info);
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnSelectedCountChanged(int value) => UpdateSelectAllText();

    /// <summary>
    ///     Publishes the checked codes to the working set as positions. A position carries the code
    ///     and its title; the description is filled on the «Позиции» tab.
    /// </summary>
    [RelayCommand]
    private void ApplySet()
    {
        // The user may have edited rows on the «Справочники» tab; the set must match the editor.
        if (!TrySyncFromEditor()) return;

        if (_checkedCodes.Count == 0)
        {
            SetStatus("Отметьте коды в дереве, чтобы собрать рабочий набор.", StatusMessageType.Error);
            return;
        }

        var selected = _entries.Where(entry => _checkedCodes.Contains(entry.Code)).ToList();
        var positions = selected
            .Select(entry => new ClassifierPosition(entry.Code, description: null, entry.Title))
            .ToList();

        // The set starts from scratch: the «Позиции» tab drops its preserved rows, so the titles of
        // the заготовка reach the positions even when they existed before.
        _workingSet.SetPositions(positions, resetRows: true);

        SetStatus($"Рабочий набор: {positions.Count} позиций.", StatusMessageType.Info);
    }
}
