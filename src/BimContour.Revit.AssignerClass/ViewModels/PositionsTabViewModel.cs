using System.Collections.ObjectModel;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Library;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     Represents the «Позиции» tab: the working-set positions with their AI descriptions. The
///     working set comes from the «Коды» tab; descriptions are edited here and published back by an
///     explicit «Применить набор» — save/load of the library and «Очистить описания» publish the
///     current rows immediately instead — so the AI pipeline never reads a half-edited set.
/// </summary>
public sealed partial class PositionsTabViewModel : StatusViewModelBase
{
    private readonly WorkingSetService _workingSet;
    private readonly PositionsLibraryStore _store;
    private readonly ProjectContextStore _contextStore;
    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly NotificationService _notify;
    private readonly InputPromptService _input;
    private readonly ILogger<PositionsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    [ObservableProperty] private PositionRowViewModel? _selectedPosition;
    [ObservableProperty] private string? _selectedLibraryName;
    [ObservableProperty] private int _positionCount;

    /// <summary>
    ///     Creates the tab view model with the working set, the positions library and the shared
    ///     services.
    /// </summary>
    public PositionsTabViewModel(
        WorkingSetService workingSet,
        PositionsLibraryStore store,
        ProjectContextStore contextStore,
        JsonSettingsStore<AppSettings> settings,
        NotificationService notify,
        InputPromptService input,
        ILogger<PositionsTabViewModel> logger)
    {
        _workingSet = workingSet;
        _store = store;
        _contextStore = contextStore;
        _settings = settings;
        _notify = notify;
        _input = input;
        _logger = logger;

        // The working set is shared with the «Коды» tab: a new set there must appear here without
        // reopening the window. Both services are singletons, so the subscription lives on.
        _workingSet.Changed += OnWorkingSetChanged;
    }

    /// <summary>The positions of the working set, in the order the codes were selected.</summary>
    public ObservableCollection<PositionRowViewModel> Positions { get; } = new();

    /// <summary>The names of the saved position sets, sorted.</summary>
    public ObservableCollection<string> LibraryNames { get; } = new();

    /// <summary>
    ///     Binds the tab to the active document and refills the table from the working set, keeping
    ///     the edits of rows whose code is still present.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;

        // Reading the settings normalizes the library path before the store lists its directory.
        _settings.Load();

        RefreshLibraryNames();
        SetRowsFromWorkingSet(preserveExisting: true);

        SetStatus(PositionCount == 0
                ? "Рабочий набор пуст: отметьте коды на вкладке «Коды» и нажмите «Применить набор»."
                : $"Позиций в рабочем наборе: {PositionCount}. Проверьте описания.",
            StatusMessageType.Info);
    }

    [RelayCommand]
    private void RefreshFromWorkingSet()
    {
        SetRowsFromWorkingSet(preserveExisting: true);

        SetStatus(PositionCount == 0
                ? "Рабочий набор пуст: отметьте коды на вкладке «Коды» и нажмите «Применить набор»."
                : $"Из рабочего набора загружено позиций: {PositionCount}.",
            StatusMessageType.Info);
    }

    [RelayCommand]
    private void SaveToLibrary()
    {
        if (Positions.Count == 0)
        {
            SetStatus("Нет позиций для сохранения: соберите рабочий набор на вкладке «Коды».",
                StatusMessageType.Error);
            return;
        }

        var name = _input.Prompt("Сохранить контексты позиций", "Имя набора:", SelectedLibraryName ?? string.Empty);
        if (string.IsNullOrWhiteSpace(name)) return;

        name = name!.Trim();
        if (_store.Exists(name)
            && !_input.Confirm($"Набор «{name}» уже существует. Перезаписать?", "Сохранить контексты позиций"))
            return;

        var positions = BuildPositions();

        // The saved set is also the set the next tabs will use, so publish it before writing.
        _workingSet.SetPositions(positions);

        try
        {
            _store.Save(name, positions);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось сохранить контексты позиций «{Name}»", name);
            _notify.Error($"Не удалось сохранить набор «{name}»: {exception.Message}");
            return;
        }

        RefreshLibraryNames();
        SelectedLibraryName = LibraryNames.FirstOrDefault(
            existing => string.Equals(existing, name, StringComparison.OrdinalIgnoreCase));
        SetStatus($"Набор «{name}» сохранён: {positions.Count} позиций.", StatusMessageType.Info);
    }

    [RelayCommand]
    private void LoadFromLibrary()
    {
        var name = SelectedLibraryName;
        if (string.IsNullOrWhiteSpace(name))
        {
            SetStatus("Выберите сохранённый набор позиций.", StatusMessageType.Error);
            return;
        }

        IReadOnlyList<ClassifierPosition> positions;
        try
        {
            positions = _store.Read(name!);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось загрузить контексты позиций «{Name}»", name);
            _notify.Error($"Не удалось загрузить набор «{name}»: {exception.Message}");
            return;
        }

        SetRowsFromPositions(positions);
        _workingSet.SetPositions(positions);

        SetStatus($"Загружен набор «{name}»: {positions.Count} позиций.", StatusMessageType.Info);
    }

    [RelayCommand]
    private void ApplyToWorkingSet()
    {
        if (Positions.Count == 0)
        {
            SetStatus("Нет позиций: соберите рабочий набор на вкладке «Коды».", StatusMessageType.Error);
            return;
        }

        var positions = BuildPositions();
        _workingSet.SetPositions(positions);

        SetStatus($"Рабочий набор: {positions.Count} позиций.", StatusMessageType.Info);
    }

    /// <summary>
    ///     Clears the descriptions of every position and publishes the cleared set immediately, so
    ///     the empty rows can be refilled by «Заполнить с помощью ИИ».
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanClearDescriptions))]
    private void ClearDescriptions()
    {
        if (Positions.Count == 0)
        {
            SetStatus("Нет позиций: соберите рабочий набор на вкладке «Коды».", StatusMessageType.Error);
            return;
        }

        // The clear publishes the full current snapshot, so edits not yet applied by «Применить
        // набор» are applied too — the confirmation says so.
        if (!_input.Confirm(
                $"Очистить описания всех {Positions.Count} позиций и применить текущие правки строк?",
                "Очистить описания"))
            return;

        foreach (var row in Positions)
            row.Description = string.Empty;

        _workingSet.SetPositions(BuildPositions());

        SetStatus(
            $"Описания {Positions.Count} позиций очищены и переданы в рабочий набор. Заполните их заново кнопкой «Заполнить с помощью ИИ» или оставьте пустыми.",
            StatusMessageType.Info);
    }

    // Disabled while the AI fill runs: the fill writes into rows that are still empty, so a clear
    // during the fill would be silently undone by the in-flight results.
    private bool CanClearDescriptions() => !IsFilling;

    private IReadOnlyList<ClassifierPosition> BuildPositions()
        => Positions.Select(row => row.ToPosition()).ToList();

    private void OnWorkingSetChanged(bool resetRows) =>
        _dispatcher.InvokeIfNeeded(() => SetRowsFromWorkingSet(preserveExisting: !resetRows));

    private void RefreshLibraryNames()
    {
        var previous = SelectedLibraryName;

        LibraryNames.Clear();
        try
        {
            foreach (var name in _store.ListNames())
                LibraryNames.Add(name);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось прочитать библиотеку контекстов позиций");
            _notify.Error($"Не удалось прочитать библиотеку: {exception.Message}");
        }

        SelectedLibraryName = previous is null
            ? null
            : LibraryNames.FirstOrDefault(
                name => string.Equals(name, previous, StringComparison.OrdinalIgnoreCase));
    }
}
