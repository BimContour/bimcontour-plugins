using System.ComponentModel;
using System.Windows.Data;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;
using BimContour.Revit.Ui.Collections;

namespace BimContour.Revit.Tep.ViewModels;

/// <summary>
///     Вкладка «Позиции»: справочная страница каталога ТЭП — какие позиции считаются и каким методом.
///     У позиции с несколькими методами метод выбирается в колонке «Метод»: выбор сохраняется в
///     settings.json и применяется к отчёту, а вкладка «Расчёт» пересчитывается по уже прочитанной
///     модели (без повторного чтения). Строки строятся по каталогу и реестру методов Core, расчёт для
///     заполнения страницы не нужен.
/// </summary>
public sealed class TepCatalogTabViewModel
{
    private readonly TepMethodRegistry _registry = TepMethodRegistry.CreateDefault();
    private TepSettingsTabViewModel? _settingsTab;

    /// <summary>Создаёт вкладку и заполняет строки каталогом и методами по умолчанию.</summary>
    public TepCatalogTabViewModel()
    {
        Rebuild(new TepSettings());
        Rows = CollectionViewSource.GetDefaultView(AllRows);
    }

    /// <summary>
    ///     Пользователь выбрал у позиции другой метод расчёта: идентификатор позиции и метод;
    ///     <see langword="null" /> — выбор вернулся к методу по умолчанию (запись из настроек удалена).
    /// </summary>
    public event Action<string, string?>? MethodSelectionChanged;

    /// <summary>Все строки каталога до фильтрации; вкладка перестраивает их при открытии окна.</summary>
    public BulkObservableCollection<TepCatalogRowViewModel> AllRows { get; } = new();

    /// <summary>Отфильтрованное представление, привязанное к таблице; фильтры заголовков работают по нему.</summary>
    public ICollectionView Rows { get; }

    /// <summary>Строка над таблицей: что перечисляет страница и сколько в ней позиций.</summary>
    public string SummaryText => "Позиции каталога ТЭП и методы их расчёта · всего: " + AllRows.Count;

    /// <summary>
    ///     «i»-подсказка страницы: что перечисляет вкладка и как выбор метода влияет на отчёт. Текст
    ///     держится вне окна, по шаблону окна плагина.
    /// </summary>
    public string PageHint => SummaryText
                              + " Справочная страница: что плагин считает и каким методом. "
                              + "Если у позиции несколько методов, выберите нужный в колонке «Метод» — выбор сохранится "
                              + "и сразу применится к отчёту: «Расчёт» пересчитается по уже прочитанной модели. "
                              + "Значения последнего расчёта — на вкладке «Расчёт».";

    /// <summary>
    ///     Подключает вкладку «Настройки»: через неё выбор метода сохраняется в settings.json и попадает
    ///     в настройки следующего расчёта.
    /// </summary>
    /// <param name="settingsTab">Вкладка настроек расчёта.</param>
    public void AttachSettings(TepSettingsTabViewModel settingsTab)
    {
        _settingsTab = settingsTab ?? throw new ArgumentNullException(nameof(settingsTab));
    }

    /// <summary>
    ///     Перестраивает строки по сохранённым настройкам: восстанавливает выбранные у позиций методы
    ///     (неизвестный метод — метод по умолчанию). Вызывается при каждом открытии окна.
    /// </summary>
    /// <param name="settings">Настройки плагина, загруженные из settings.json.</param>
    public void Initialize(AppSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        Rebuild(settings.Tep ?? new TepSettings());
    }

    /// <summary>Строит строки каталога с методами позиции и сохранённым выбором.</summary>
    private void Rebuild(TepSettings settings)
    {
        var rows = new List<TepCatalogRowViewModel>(TepPositionCatalog.All.Count);
        foreach (TepPosition position in TepPositionCatalog.All)
        {
            IReadOnlyList<ITepPositionMethod> methods = ResolveMethods(position);
            ITepPositionMethod? selected = FindMethod(methods, settings.GetSelectedMethod(position.Id))
                                           ?? (methods.Count > 0 ? methods[0] : null);
            var row = new TepCatalogRowViewModel(position, methods, selected);
            row.MethodSelectionChanged += OnRowMethodSelectionChanged;
            rows.Add(row);
        }

        AllRows.ReplaceAll(rows);
    }

    /// <summary>Методы позиции в порядке каталога; незарегистрированные (нереализованные) пропускаются.</summary>
    private IReadOnlyList<ITepPositionMethod> ResolveMethods(TepPosition position)
    {
        var methods = new List<ITepPositionMethod>(position.MethodIds.Count);
        foreach (string methodId in position.MethodIds)
        {
            ITepPositionMethod? method = _registry.Find(position.Id, methodId);
            if (method is not null) methods.Add(method);
        }

        return methods;
    }

    /// <summary>Метод из списка по сохранённому идентификатору или <see langword="null" />.</summary>
    private static ITepPositionMethod? FindMethod(IReadOnlyList<ITepPositionMethod> methods, string? methodId)
    {
        if (string.IsNullOrWhiteSpace(methodId)) return null;

        foreach (ITepPositionMethod method in methods)
        {
            // net48: аннотаций IsNullOrWhiteSpace в BCL нет, поэтому сужение до non-null — явное.
            if (string.Equals(method.Id, methodId!.Trim(), StringComparison.Ordinal)) return method;
        }

        return null;
    }

    /// <summary>
    ///     Выбор метода в строке: сохраняет его в настройках (метод по умолчанию — без записи) и
    ///     сообщает окну, что отчёт нужно пересчитать.
    /// </summary>
    private void OnRowMethodSelectionChanged(TepCatalogRowViewModel row)
    {
        ITepPositionMethod? selected = row.SelectedMethod;
        string? methodId = selected is null
                           || string.Equals(selected.Id, row.Position.DefaultMethodId, StringComparison.Ordinal)
            ? null
            : selected.Id;

        _settingsTab?.SetSelectedMethod(row.Position.Id, methodId);
        MethodSelectionChanged?.Invoke(row.Position.Id, methodId);
    }
}
