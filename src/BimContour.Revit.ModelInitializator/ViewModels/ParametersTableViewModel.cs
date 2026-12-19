using System.Collections;
using System.ComponentModel;
using System.Windows.Data;
using BimContour.Revit.ModelInitializator.Core.Definitions;
using BimContour.Revit.ModelInitializator.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     The rows and table state of the parameters tab: the ФОП parameters, their sorting, the
///     selectable rows and the dirty/selection flags. The column filters are the shared header
///     filters of <see cref="TableFiltering" />. The owning <see cref="ParametersViewModel" />
///     forwards this state to the view and orchestrates the file and document operations.
/// </summary>
public sealed partial class ParametersTableViewModel : ObservableObject
{
    /// <summary>
    ///     The data types selectable in the table's data type column.
    /// </summary>
    internal static readonly IReadOnlyList<string> DataTypes = new[]
    {
        "TEXT", "INTEGER", "NUMBER", "LENGTH", "AREA", "VOLUME", "ANGLE",
        "CURRENCY", "YESNO", "MATERIAL", "URL", "MULTILINE_TEXT"
    };

    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly NotificationService _notify;
    private readonly List<ParameterItemViewModel> _allItems = new();

    private TableFilterController? _tableFilter;

    [ObservableProperty]
    private int _itemCount;

    [ObservableProperty]
    private bool _hasSelection;

    [ObservableProperty]
    private bool _isDirty;

    /// <summary>
    ///     The filtered and sorted view bound to the table. The column filters are applied to this
    ///     view by its <see cref="TableFilterController" />.
    /// </summary>
    public ICollectionView Items { get; }

    /// <summary>
    ///     The groups a parameter can be placed under in the element properties.
    /// </summary>
    public IReadOnlyList<ParameterGroupOption> TargetGroupOptions { get; } = new[]
    {
        new ParameterGroupOption(ParameterTargetGroup.IdentityData, "Идентификация"),
        new ParameterGroupOption(ParameterTargetGroup.Geometry, "Размеры"),
        new ParameterGroupOption(ParameterTargetGroup.Text, "Текст"),
        new ParameterGroupOption(ParameterTargetGroup.Construction, "Конструкция"),
        new ParameterGroupOption(ParameterTargetGroup.Graphics, "Графика"),
        new ParameterGroupOption(ParameterTargetGroup.Materials, "Материалы и отделка"),
        new ParameterGroupOption(ParameterTargetGroup.Data, "Данные"),
        new ParameterGroupOption(ParameterTargetGroup.Other, "Прочее")
    };

    public IReadOnlyList<string> DataTypeChoices => DataTypes;

    private string _sortColumn = "Name";

    private bool _sortAscending = true;

    public string NameSortIndicator => IndicatorFor("Name");

    public string DataTypeSortIndicator => IndicatorFor("DataType");

    public string GroupSortIndicator => IndicatorFor("Group");

    public string BindingKindSortIndicator => IndicatorFor("BindingKind");

    public string DescriptionSortIndicator => IndicatorFor("Description");

    public string StatusSortIndicator => IndicatorFor("Status");

    public ParametersTableViewModel(JsonSettingsStore<AppSettings> settings, NotificationService notify)
    {
        _settings = settings;
        _notify = notify;
        Items = CollectionViewSource.GetDefaultView(_allItems);
    }

    /// <summary>
    ///     Every row of the current ФОП, before filtering.
    /// </summary>
    public IReadOnlyList<ParameterItemViewModel> AllItems => _allItems;

    /// <summary>
    ///     The selected rows of the visible table.
    /// </summary>
    public IReadOnlyList<ParameterItemViewModel> SelectedItems => Items
        .Cast<ParameterItemViewModel>()
        .Where(item => item.IsSelected)
        .ToList();

    /// <summary>
    ///     Clears the table and its dirty/selection flags, keeping the column filters.
    /// </summary>
    public void Reset()
    {
        _allItems.Clear();
        Items.Refresh();
        ItemCount = 0;
        IsDirty = false;
        HasSelection = false;
    }

    /// <summary>
    ///     Adds a row and starts tracking its edits.
    /// </summary>
    public void AddItem(ParameterItemViewModel item)
    {
        item.PropertyChanged += OnItemPropertyChanged;
        _allItems.Add(item);
    }

    /// <summary>
    ///     Applies the current sorting and the column filters after the rows were replaced.
    /// </summary>
    public void CompleteRefresh()
    {
        ApplySort();
        Items.Refresh();

        // The source list does not notify the table controller, so its column choices must be
        // rebuilt explicitly; selections whose values disappeared are dropped (the previous
        // filter options behaved the same way).
        _tableFilter?.RevalidateFilters();
        UpdateCount();
    }

    /// <summary>
    ///     Wires the shared header filters: every filter change refreshes the visible row counter.
    /// </summary>
    public void AttachTableFilter(TableFilterController controller)
    {
        if (_tableFilter is not null) return;

        _tableFilter = controller;
        controller.Changed += (_, _) => UpdateCount();
        UpdateCount();
    }

    /// <summary>
    ///     Selects or clears the selection on every visible row.
    /// </summary>
    public void SelectAll(bool select)
    {
        foreach (var item in Items.Cast<ParameterItemViewModel>())
            item.IsSelected = select;
    }

    [RelayCommand]
    private void ShowStatusDetails(ParameterItemViewModel? item)
    {
        if (item is null) return;

        var message = item.Presence switch
        {
            ParameterPresence.PartiallyCorrect => item.PartialReason,
            ParameterPresence.FullyCorrect => $"Параметр «{item.Name}» полностью совпадает с проектом.",
            ParameterPresence.Duplicate => $"Параметр «{item.Name}» дублируется в проекте: есть несколько параметров с таким же именем (общие/проекта).",
            _ => $"Параметр «{item.Name}» отсутствует в проекте."
        };

        _notify.Info(message);
    }

    [RelayCommand]
    private void Sort(string column)
    {
        if (_sortColumn == column)
            _sortAscending = !_sortAscending;
        else
        {
            _sortColumn = column;
            _sortAscending = true;
        }

        OnPropertyChanged(nameof(NameSortIndicator));
        OnPropertyChanged(nameof(DataTypeSortIndicator));
        OnPropertyChanged(nameof(GroupSortIndicator));
        OnPropertyChanged(nameof(BindingKindSortIndicator));
        OnPropertyChanged(nameof(DescriptionSortIndicator));
        OnPropertyChanged(nameof(StatusSortIndicator));
        CompleteRefresh();
    }

    private void ApplySort()
    {
        if (Items is not ListCollectionView view) return;

        view.CustomSort = new ParameterSortComparer(KeyFor(_sortColumn), _sortAscending);
    }

    private static Func<ParameterItemViewModel, string> KeyFor(string column) => column switch
    {
        "DataType" => item => item.DataType,
        "Group" => item => item.Group,
        "BindingKind" => item => item.BindingKind,
        "Description" => item => item.Description,
        "Status" => item => item.StatusText,
        _ => item => item.Name
    };

    private string IndicatorFor(string column)
        => _sortColumn == column ? (_sortAscending ? "▲" : "▼") : string.Empty;

    private void UpdateCount() => ItemCount = Items.Cast<object>().Count();

    private void OnItemPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ParameterItemViewModel.Name):
            case nameof(ParameterItemViewModel.DataType):
            case nameof(ParameterItemViewModel.Group):
            case nameof(ParameterItemViewModel.Description):
            case nameof(ParameterItemViewModel.Visible):
            case nameof(ParameterItemViewModel.UserModifiable):
                IsDirty = _allItems.Any(item => item.IsModified);
                break;
            case nameof(ParameterItemViewModel.TargetGroup):
                SaveTargetGroups();
                break;
            case nameof(ParameterItemViewModel.IsSelected):
                HasSelection = _allItems.Any(item => item.IsSelected);
                break;
        }
    }

    private void SaveTargetGroups()
    {
        var settings = _settings.Load();
        settings.ParameterGroups = _allItems
            .Where(item => item.TargetGroup != ParameterTargetGroup.Other)
            .ToDictionary(item => item.Guid.ToString("D"), item => item.TargetGroup);
        _settings.Save(settings);
    }

    /// <summary>
    ///     Keeps the previous ordinal, case-insensitive ordering of the table rows.
    /// </summary>
    private sealed class ParameterSortComparer : IComparer
    {
        private readonly Func<ParameterItemViewModel, string> _key;
        private readonly int _direction;

        public ParameterSortComparer(Func<ParameterItemViewModel, string> key, bool ascending)
        {
            _key = key;
            _direction = ascending ? 1 : -1;
        }

        public int Compare(object? x, object? y)
        {
            if (x is not ParameterItemViewModel left || y is not ParameterItemViewModel right) return 0;

            return _direction * StringComparer.OrdinalIgnoreCase.Compare(_key(left), _key(right));
        }
    }
}
