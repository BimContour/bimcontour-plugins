# ModelComparer — спецификация

Новый модуль `BimContour.Revit.ModelComparer` (+ `.Core`): сравнение **двух открытых версий одной модели**
(старая и новая версии). Отчёт показывает:

1. **элементы, которых нет в одной модели, но есть в другой** (удалённые / добавленные);
2. у **сопоставленных** элементов — расхождения параметра **«Код по классификатору»**
   (изменился / появился / пропал);
3. у **сопоставленных** элементов — **проверка персистентности геометрии**: изменились ли габариты
   и объём элемента, независимо от кода и параметров.

Все три проверки выполняет одна кнопка «Сравнить модели»: геометрия читается в том же проходе
снимка при включённой галочке «Проверять геометрию» (`AppSettings.IncludeGeometry`, по умолчанию
включена).

«Dashboard» — отдельная вкладка «Дашборд»: счётчики по статусам, круговые диаграммы «Расхождения по
видам» и «Геометрия», разбивка по категориям и кнопки
**«Выделить в старой модели» / «Выделить в новой модели»** (модель при необходимости активируется).
В модель ничего не пишется: только чтение, таблица и выделение. В будущем плагин будет проверять
больше параметров в зависимости от кода — `ModelComparator` (Core) остаётся точкой расширения правил
сравнения, строка отчёта уже несёт пару снимков элемента.

## UX

Окно `MainView` (`PluginWindow`, 3 вкладки, кнопка «Инструкция» из `PluginMainViewModelBase`).
Немодальное, Fluent-тема, размер/ширины колонок персистятся (`UiSettings`). Заголовок окна —
локализованный `ModelComparerPlugin.DisplayName`.

### Вкладка «Сравнение»

- Блок «1. Модели»: два `ComboBox` — **«Старая модель»** (`OriginalDocument`) и **«Новая модель»**
  (`ModifiedDocument`), список открытых документов проекта (`Application.Documents`, без семейств).
  Кнопка **«Обновить список»**. Если открыто ровно два документа — они подставляются автоматически
  (первый по Title — старая, второй — новая). Выбор одного и того же документа дважды — ошибка в
  строке состояния.
- Блок «2. Что сравнивать»: поле **«Параметр кода»** (текст, дефолт **«Код по классификатору»**,
  пустое заменяется дефолтом) + `(i)`-подсказка «Имя параметра кода. Значение читается с типа, затем
  с экземпляра.»
- Кнопка **«Сравнить модели»** (крупная). Во время прогона `IsBusy`, повторный запуск заблокирован;
  показывается `ProgressWindowService` («Сравнение моделей», фазы «Чтение старой модели…»,
  «Чтение новой модели…»).
- Строка состояния (`StatusMessageBar`): результат/ошибка; сводка последнего прогона — текст
  `ComparisonSummaryText.Format(...)`.
- После успешного сравнения окно автоматически переключается на вкладку «Дашборд».
- Окно немодальное: список документов обновляется при каждом открытии окна и при `Activated`
  (в фоновом режиме, без потери выбранных пар), а сравнение резолвит документы по ключу заново на
  Revit-потоке — закрытие сравниваемого документа даёт понятную ошибку.

### Вкладка «Дашборд»

- Карточки-счётчики последнего сравнения (`ComparisonSummary` + пара документов):
  «Старая модель: N», «Новая модель: M», «Сопоставлено: P», «Только в старой: A»,
  «Только в новой: B», «Код изменился: C», «Код появился: D», «Код пропал: E»,
  «Геометрия изменилась: F»; под карточками — строка «Геометрия: без изменений — X · нет данных — Y».
- Две круговые диаграммы (`OxyPlot`): «Расхождения по видам» (шесть статусов) и «Геометрия»
  (изменилась / без изменений / нет данных). Диаграммы строятся из сводки и не интерактивны.
- Таблица **«Расхождения по категориям»** — только категории, где есть хоть одно расхождение.
  Колонки: Категория, «Только в старой», «Только в новой», «Код изменился», «Код появился»,
  «Код пропал», «Геометрия изменилась», кнопки **«В старой»** / **«В новой»** (выделить в соответствующей модели все
  элементы строки: слева — элементы, существующие в старой модели, справа — в новой; кнопка
  недоступна, если выделять нечего). Сортировка: по сумме расхождений убыванию, затем по категории.
- Кнопки у карточек: «Только в старой» → выделить эти элементы в старой модели; «Только в новой» →
  в новой; «Код изменился/появился/пропал» → две кнопки «В старой» / «В новой» (выделить элементы
  расхождений по коду в выбранной модели).
- Пустое состояние до первого прогона: «Выполните сравнение, чтобы увидеть сводку.»
- Строка состояния (`StatusMessageBar`) — feedback выделения (`SelectionOutcome.Message`).

### Вкладка «Результаты»

Одна строка на расхождение (`ComparisonRow`, см. Core). Колонки (с фильтрами
`tables:TableFiltering.FilterPath`; заголовки строками):

| Колонка | Содержимое |
|---|---|
| Статус | «Только в старой» / «Только в новой» / «Код изменился» / «Код появился» / «Код пропал» / «Геометрия изменилась», цветом |
| Категория | имя категории (`ValuesOnly="True"`) |
| Семейство | семейство (для системных семейств — имя типа) |
| Тип | имя типоразмера |
| Имя | `Element.Name` |
| Старый Id | Id в старой модели (пусто, если элемента там нет) |
| Новый Id | Id в новой модели (пусто, если нет) |
| Старый код | значение параметра кода в старой модели |
| Новый код | значение параметра кода в новой модели |
| Объём, м³ | у строки «Геометрия изменилась» — объём «было → стало» |
| Уровень | имя уровня |

- Кнопки: **«Выделить в старой»**, **«Выделить в новой»** (выделенные строки, иначе все строки
  таблицы — с учётом фильтров колонок), **«Копировать Id»** (строки: `СтарыйId;НовыйId`, пустая
  сторона — пустая строка). Двойной клик по строке — выделить в модели: если элемент есть только в
  одной — в ней, если в обеих — в новой.
- Счётчик «Показано X из Y» (`tables:TableFiltering.CounterTarget`), оверлей пустой таблицы
  (`TableEmptyOverlay`): «Выполните сравнение», «Различий не найдено».
- Строка состояния — сводка и feedback выделения (`IsBusy` на время выделения).
- Массовая замена строк — только `BulkObservableCollection.ReplaceAll` (одно Reset-уведомление).

### Выделение в модели

- Целевая модель определяется по `DocumentIdentity.Key` среди открытых документов. Если она не
  активна — `UIApplication.OpenAndActivateDocument(PathName)` (документ уже открыт, API его
  активирует). Документ без пути (не сохранён) активировать нельзя — понятное сообщение.
- Только `id > 0` (R22/R23: большие Id приходят отрицательными — пропускаются), существующие
  элементы, лимит `MaxSelectInRevitCount = 10 000` (сообщение с просьбой сузить фильтр),
  `Selection.SetElementIds`; `ShowElements` не вызывается — вид не переключается и не приближается к
  элементу, элементы просто становятся выделенными. Всё — на Revit-потоке (`RevitTaskExecutor.Post`).

## Сопоставление элементов

- **Ключ сопоставления — `Element.UniqueId`** (стабилен между версиями/сохранениями файла). Id
  документ-локальны и не сопоставляются.
- Сравниваются **экземпляры модельных категорий**: `Category.CategoryType == CategoryType.Model`,
  без шумовых категорий (как `NoiseCategories` у ParameterValidator): связи (`OST_RvtLinks`), оси
  (`OST_Grids`), уровни (`OST_Levels`), импорт (`OST_ImportObjectStyles`). Типы элементов
  (`ElementType`) в отчёт не входят; семейство/тип читаются как поля экземпляра.
- Поля снимка: UniqueId, ElementId, категория, семейство, тип, имя, уровень, код.
- **Код** читается из параметра с именем `CodeParameterName`: сначала с типа элемента
  (`GetTypeId` → `ElementType`; кэш по id типа), затем с экземпляра. Только `StorageType.String`;
  trim; пустое значение = кода нет. Сравнение кодов — `OrdinalIgnoreCase` после trim.
- Статусы пары (код): оба пусты или равны → расхождения нет (строка не показывается); оба заполнены
  и различны → «Код изменился»; в старой пусто, в новой заполнен → «Код появился»; в старой
  заполнен, в новой пуст → «Код пропал».
- Порядок строк детерминирован: по статусу (`OnlyInOriginal`, `OnlyInModified`, `CodeChanged`,
  `CodeAdded`, `CodeLost`), внутри — категория, семейство, тип, UniqueId (Ordinal).

## Контракты Core

`BimContour.Revit.ModelComparer.Core`, `netstandard2.0`, без ссылок на Revit. Только чистые данные и
алгоритм; локализованные подписи статусов — в UI, сводка — в Core (`Summary/ComparisonSummaryText`).

### `Comparison/ElementSnapshot`

```csharp
public sealed class ElementSnapshot
{
    public ElementSnapshot(long elementId, string uniqueId, string categoryName, string familyName,
        string typeName, string name, string levelName, string? classificationCode = null,
        bool isRoom = false, string? sourceKey = null, string? sourceName = null,
        ElementGeometry? geometry = null);
    public long ElementId { get; }
    public string UniqueId { get; }
    public string CategoryName { get; }
    public string FamilyName { get; }
    public string TypeName { get; }
    public string Name { get; }
    public string LevelName { get; }
    public string ClassificationCode { get; } // trimmed, пусто — кода нет
    public bool IsRoom { get; }
    public string SourceKey { get; }
    public string SourceName { get; }
    public bool IsFromLink { get; }
    public ElementGeometry? Geometry { get; } // null — геометрия не читалась; None — геометрии нет
}
```

### `Comparison/ElementGeometry`, `Comparison/GeometryComparer`

```csharp
public readonly struct GeometryBounds
{
    public GeometryBounds(double minX, double minY, double minZ, double maxX, double maxY, double maxZ);
    public double MinX { get; } public double MinY { get; } public double MinZ { get; }
    public double MaxX { get; } public double MaxY { get; } public double MaxZ { get; }
}

public sealed class ElementGeometry
{
    public static ElementGeometry None { get; }
    public ElementGeometry(GeometryBounds bounds, double volumeCubicMeters);
    public bool HasGeometry { get; }
    public GeometryBounds Bounds { get; }            // миллиметры
    public double VolumeCubicMeters { get; }
}

public enum GeometryState { NotCompared, Unavailable, Equal, Changed }

public static class GeometryComparer
{
    public const double DefaultToleranceMillimeters = 1.0;
    public const double RelativeVolumeTolerance = 0.001;
    public static GeometryState Compare(ElementGeometry? original, ElementGeometry? modified,
        double toleranceMillimeters = DefaultToleranceMillimeters);
}
```

### `Comparison/ComparisonRow`

```csharp
public enum ComparisonRowKind
{
    OnlyInOriginal, OnlyInModified, CodeChanged, CodeAdded, CodeLost, GeometryChanged
}

public sealed class ComparisonRow
{
    public ComparisonRow(ComparisonRowKind kind, ElementSnapshot? original, ElementSnapshot? modified,
        GeometryState geometryState = GeometryState.NotCompared);
    public ComparisonRowKind Kind { get; }
    public ElementSnapshot? Original { get; }       // null для OnlyInModified
    public ElementSnapshot? Modified { get; }       // null для OnlyInOriginal
    public GeometryState GeometryState { get; }     // Changed у строки GeometryChanged
    public bool IsGeometryChanged { get; }
    public ElementGeometry? OriginalGeometry { get; }
    public ElementGeometry? ModifiedGeometry { get; }
    public string UniqueId { get; }
    public long? OriginalElementId { get; }
    public long? ModifiedElementId { get; }
    public string CategoryName { get; }
    public string FamilyName { get; }
    public string TypeName { get; }
    public string Name { get; }
    public string LevelName { get; }
    public string OriginalCode { get; }
    public string ModifiedCode { get; }
}
```

Инвариант: ровно одна сторона `null` для `OnlyInOriginal`/`OnlyInModified`; обе не-null для
кодовых статусов. Показываемые поля берутся с имеющейся стороны (при обеих — с новой модели).

### `Comparison/ComparisonSummary`, `Comparison/CategoryComparison`

```csharp
public sealed class ComparisonSummary
{
    public int OriginalElementCount { get; }
    public int ModifiedElementCount { get; }
    public int MatchedCount { get; }
    public int OnlyInOriginalCount { get; }
    public int OnlyInModifiedCount { get; }
    public int CodeChangedCount { get; }
    public int CodeAddedCount { get; }
    public int CodeLostCount { get; }
    public int CodeEqualCount { get; }   // сопоставленные пары с совпавшим (в т.ч. пустым) кодом
    public int GeometryChangedCount { get; }
    public int GeometryEqualCount { get; }
    public int GeometryUnavailableCount { get; }
    public int DifferenceCount { get; }  // сумма шести статусов — строк отчёта
}

public sealed class CategoryComparison
{
    public string CategoryName { get; }
    public int OriginalCount { get; }
    public int ModifiedCount { get; }
    public int MatchedCount { get; }
    public int OnlyInOriginalCount { get; }
    public int OnlyInModifiedCount { get; }
    public int CodeChangedCount { get; }
    public int CodeAddedCount { get; }
    public int CodeLostCount { get; }
    public int GeometryChangedCount { get; }
    public int DifferenceCount { get; }
}
```

`CategoryComparison` — union категорий обоих снимков (по всем элементам, не только расхождениям),
сортировка по имени Ordinal.

### `Comparison/ComparisonReport`

```csharp
public sealed class ComparisonReport
{
    public static ComparisonReport Empty { get; }
    public IReadOnlyList<ComparisonRow> Rows { get; }
    public ComparisonSummary Summary { get; }
    public IReadOnlyList<CategoryComparison> Categories { get; }
}
```

### `Comparison/ModelComparator`

```csharp
public sealed class ModelComparator
{
    public ComparisonReport Compare(
        IReadOnlyList<ElementSnapshot> originalElements,
        IReadOnlyList<ElementSnapshot> modifiedElements,
        double geometryToleranceMillimeters = GeometryComparer.DefaultToleranceMillimeters);
}
```

- null-аргументы → `ArgumentNullException`; пустые списки допустимы.
- Сопоставление: словарь `UniqueId → snapshot` (Ordinal; первое вхождение выигрывает; повтор
  UniqueId внутри одного снимка и пустой UniqueId не сопоставляются и попадают строками
  «только в этой модели»).
- Счётчики `ComparisonSummary` — по фактическим входным спискам (включая непарные дубли).
- `CategoryComparison` считает `MatchedCount` как пары, у которых обе стороны одной категории (при
  расхождении категорий пара учитывается по категории новой стороны; редкий случай, главное —
  детерминированность).

### `Summary/ComparisonSummaryText`

```csharp
public static class ComparisonSummaryText
{
    public static string Format(ComparisonSummary summary);
}
```

Точный формат (разделитель `" · "`):
`"В старой модели: {O} · в новой: {M} · сопоставлено: {P} · только в старой: {A} · только в новой: {B} · код изменился: {C} · код появился: {D} · код пропал: {E} · геометрия изменилась: {F}"`,
числа без разделителей групп (`InvariantCulture`). Пример:
`"В старой модели: 1200 · в новой: 1210 · сопоставлено: 1150 · только в старой: 50 · только в новой: 60 · код изменился: 7 · код появился: 2 · код пропал: 1 · геометрия изменилась: 4"`.

## Контракты Revit-слоя

- `Models/AppSettings : UiSettings` — `string CodeParameterName = "Код по классификатору"`,
  `bool IncludeLinkedElements` (по умолчанию `false`), `bool IncludeGeometry` (по умолчанию `true`).
- `Models/OpenDocumentInfo` — `string Key`, `string Title`, `string PathName`, `string DisplayName`
  (Title; для документа без пути — `Title + " — не сохранён"`), конструктор
  `(string key, string title, string pathName)`.
- `Models/ComparisonRunResult` — `ComparisonReport Report`, `string OriginalDocumentKey`,
  `string ModifiedDocumentKey`, `string OriginalTitle`, `string ModifiedTitle`,
  `bool IncludeLinkedElements`, `IReadOnlyList<LinkSnapshotInfo> OriginalLinks`/`ModifiedLinks`,
  `bool IncludeGeometry`; конструктор со всеми аргументами.
- `Models/SelectionOutcome` — `bool Success`, `string Message`, `int Count`;
  `static Succeeded(string message, int count)`, `static Failed(string message)`.
- `Services/DocumentCatalogService` — ctor `(ILogger<DocumentCatalogService>)`;
  `IReadOnlyList<OpenDocumentInfo> GetOpenDocuments(UIApplication uiApplication)`: открытые документы
  `Application.Documents`, без семейств (`IsFamilyDocument`), ключ — `DocumentIdentity.Key`, сортировка
  по Title OrdinalIgnoreCase. Вызывается только на Revit-потоке.
- `Services/ModelSnapshotReader` — ctor `(ILogger<ModelSnapshotReader>, ModelGeometryReader)`;
  `IReadOnlyList<ElementSnapshot> Read(Document document, string codeParameterName,
  Action<string, int, int>? progress = null, bool includeGeometry = false)`:
  `FilteredElementCollector` + `WhereElementIsNotElementType` + `ElementMulticategoryFilter` по id
  модельных категорий (из `document.Settings.Categories`, `CategoryType.Model`, минус шумовые);
  кэш данных типа по id типа; чтение best-effort (исключение по элементу логируется debug и даёт
  пустые поля, прогон не падает); геометрия читается для каждого элемента при `includeGeometry`;
  прогресс — `progress("Чтение ...", done, total)` раз в 1000 элементов.
- `Services/ModelGeometryReader` — ctor `(ILogger<ModelGeometryReader>)`;
  `ElementGeometry? Read(Element element)`: `element.get_Geometry` с `ComputeReferences=false`,
  `IncludeNonVisibleObjects=false`, `DetailLevel=Medium`; обход `Solid`/`Curve`/`Mesh`/`Point`,
  `GeometryInstance` — через `GetSymbolGeometry()` с трансформом экземпляра; габариты всех солидов
  объединяются в один бокс, объёмы суммируются; перевод в миллиметры и м³ через `UnitUtils`;
  исключение по элементу или отсутствие `get_Geometry` → `null` («нет данных»), пустая
  геометрическая репрезентация → `ElementGeometry.None`.
- `Services/ModelComparisonService` — ctor `(ModelSnapshotReader, ILogger<ModelComparisonService>)`;
  `ComparisonRunResult Compare(UIApplication uiApplication, string originalDocumentKey,
  string modifiedDocumentKey, string codeParameterName, bool includeLinkedElements,
  bool includeGeometry, Action<string, int, int>? progress = null)`:
  резолвит оба документа по ключу среди открытых (иначе `InvalidOperationException` с понятным
  текстом), читает снимки, вызывает `ModelComparator.Compare`, возвращает результат с ключами/именами
  документов и флагом чтения геометрии.
- `Services/ModelSelectionService` — ctor `(ILogger<ModelSelectionService>)`;
  `SelectionOutcome Select(UIApplication uiApplication, string targetDocumentKey,
  IReadOnlyList<long> elementIds)`: активация целевого документа при необходимости, guard'ы,
  `SetElementIds` (без `ShowElements`: вид не меняется), лимит 10 000. Никогда не бросает — исключения превращаются в
  `Failed`.
- Все обращения к Revit из окна — `RevitTaskExecutor.Post`; UI — `Dispatcher.InvokeIfNeeded`.

## Контракты UI (ViewModel/View имена и конструкторы)

- `ViewModels/MainViewModel : PluginMainViewModelBase` — ctor
  `(CompareTabViewModel, DashboardTabViewModel, ResultsTabViewModel, RevitTaskExecutor,
  JsonSettingsStore<AppSettings>, InstructionManager, ILogger<MainViewModel>)`;
  свойства `CompareTab`, `DashboardTab`, `ResultsTab`, `SelectedTabIndex`; методы
  `Initialize(UIApplication)`, `AppSettings CollectSettings()`; на активации окна обновляет список
  документов. Результаты сравнения **не сбрасываются** при смене активного документа (выделение само
  активирует нужную модель); сбрасываются при новом сравнении/`Clear`.
- `ViewModels/CompareTabViewModel` — ctor `(DocumentCatalogService, ModelComparisonService,
  ResultsTabViewModel, DashboardTabViewModel, ParametersTabViewModel, RevitTaskExecutor,
  ProgressWindowService, ILogger<CompareTabViewModel>)`; свойства `ObservableCollection<OpenDocumentInfo> Documents`,
  `OpenDocumentInfo? OriginalDocument`, `OpenDocumentInfo? ModifiedDocument`, `string CodeParameterName`,
  `bool IncludeLinkedElements`, `bool IncludeGeometry`, `bool IsBusy`, `string StatusMessage`,
  `bool IsError`, `string SummaryText`; команды
  `RefreshDocumentsCommand`, `CompareCommand`; методы `Attach(UIApplication)`,
  `ApplySettings(AppSettings)`, `ApplyTo(AppSettings)`, `RefreshDocuments()`; событие
  `event Action? RunCompleted` (успешный прогон → `MainViewModel` переключает на дашборд).
- `ViewModels/DashboardTabViewModel` — ctor `(RevitTaskExecutor, ModelSelectionService,
  ILogger<DashboardTabViewModel>)`; `ShowReport(ComparisonRunResult)`, `Clear()`; счётчики
  (свойства), в т.ч. `GeometryChangedCount`/`GeometryEqualCount`/`GeometryUnavailableCount`,
  `string GeometryTotalsText`, `bool HasGeometryReport`, `bool HasCharts`, диаграммы
  `PlotModel StatusChart`/`GeometryChart`, `ObservableCollection<CategorySummaryRowViewModel> Categories`,
  команды шести групп выделения (включая `SelectGeometryChangedCommand`), `bool IsBusy`, статус
  `SelectionMessage`.
- `ViewModels/ComparisonChartFactory` — построение диаграмм `StatusChart`/`GeometryChart` из
  `ComparisonSummary` (`OxyPlot`, цвета статусов и темы).
- `ViewModels/CategorySummaryRowViewModel` — строка дашборда: `CategoryName`, счётчики (включая
  `GeometryChangedCount`), команды `SelectInOriginalCommand` / `SelectInNewCommand` (через делегат
  из дашборда).
- `ViewModels/ResultsTabViewModel` — ctor `(RevitTaskExecutor, ModelSelectionService,
  ILogger<ResultsTabViewModel>)`; `ShowReport(ComparisonRunResult)`, `Clear()`,
  `AttachTableFilter(TableFilterController)`, `SetSelectedRows(IReadOnlyList<ResultRowViewModel>)`,
  команды `SelectInOriginalCommand`, `SelectInNewCommand`, `SelectRowCommand(ResultRowViewModel)`,
  `CopyIdsCommand`; `BulkObservableCollection<ResultRowViewModel> AllRows`, `ICollectionView Rows`,
  `IsEmpty`, `EmptyMessage`, `HasSelection`, `SelectionMessage`, `SummaryText`.
- `ViewModels/ResultRowViewModel` — строка таблицы: `ComparisonRow` + подписи/цвет статуса,
  `OriginalIdText`/`ModifiedIdText` (пусто для отсутствующей стороны), `IsGeometryChanged`,
  `GeometryVolumeText`.
- `Views/MainView` (окно), `Views/CompareTabView`, `Views/DashboardTabView`, `Views/ResultsTabView` —
  XAML + code-behind по шаблону `BimContour.Revit.Sample`/`BimContour.Revit.DuplicateFinder`
  (`PluginTitleBar`, `FilterableTableStyle`, `StatusMessageBar`, `TableEmptyOverlay`).
- `Managers/ModelComparerManager` — ctor `(MainViewModel, MainView, JsonSettingsStore<AppSettings>,
  ILogger<ModelComparerManager>)`; `Run(UIApplication)`, `static PersistGeometryIfShown()`.
- `docs-for-user/`: `01. Начало работы.md`, `02. Сравнение.md`, `03. Дашборд.md`,
  `04. Результаты.md` (по стилю DuplicateFinder/ParameterValidator, кратко, с таблицами).

## DI (Host.cs, пишет Lead)

`services.AddLoggingDefaults(controlledApplication, "ModelComparer")`,
`JsonSettingsStore<AppSettings>("ModelComparer")`, `RevitTaskExecutor`, `ProgressWindowService`,
`DocumentCatalogService`, `ModelGeometryReader`, `ModelSnapshotReader`, `ModelComparisonService`,
`ModelSelectionService`,
`ModelParameterReader`, все ViewModel/View (включая `ParametersTabViewModel`/`ParametersTabView`),
`ModelComparerManager`, `InstructionManager(() => ModelComparerPlugin.DisplayName, docsRoot)`.

## Имена и подключение

- `IBimContourPlugin.Name` — `"BimContour.Revit.ModelComparer"`; `DisplayName` — «Сравнение моделей» /
  `Model Comparison`; текст кнопки — «Сравнение\nмоделей» / `Compare\nmodels`; `LocalizedText` +
  `IsRussian()`; `LocalizedText`-константы `DisplayName`, `RibbonButtonText`, тултип и описание.
- Панель ленты — `BimContourGroups.Model`, идемпотентно (`BimContourPanel.GetOrCreatePanel` +
  `HasPushButton<StartupCommand>`), иконки `RibbonIcons.For<StartupCommand>()`.
- Данные — `C:\Users\Public\Documents\BimContour\ModelComparer\` (`settings.json`, `logs`),
  справка копируется host'ом в `docs-for-user/ModelComparer`.
- Иконки (`icons.json`, `make icons`): `RibbonIcon16/32` — `file-compare`, `TabCompare16` —
  `compare-horizontal`, `TabDashboard16` — `view-dashboard-outline`, `TabParameters16` —
  `format-list-checks`, `TabResults16` — `table-search`, `TabInstruction16` — `help-circle-outline`,
  `StatusError16` — `alert-circle-outline`.

## Вкладка «Параметры» (обязательные параметры кода)

Расширение после успешного сравнения: у **сопоставленных пар, у которых код классификатора совпал**
(`MatchedElementPair.CodeMatched` — оба кода непустые и равны после trim без учёта регистра),
сравниваются **обязательные параметры этого кода** из «Таблицы по заполнению BIM-модели» (.xlsx —
тот же формат, что у CodeSchedules/ParameterValidator). Вкладка показывает строки этих пар, а также
**элементы без пары** — элементы с этим же кодом, которые есть только в старой или только в новой
модели (значения читаются из единственной модели, где элемент есть, статус строки — «Только в
старой»/«Только в новой»). Выбранный код (например, «12.03») задаёт набор динамических столбцов —
обязательных параметров этого кода; статичные столбцы (Статус, Категория, Имя, Семейство, Тип,
Уровень) остаются всегда. В списке кодов есть и коды, которые встречаются только у элементов без
пары, — иначе такие элементы было бы не выбрать.

### UX вкладки

- Блок «Таблица параметров»: поле пути к .xlsx (только чтение из настроек/диалога) + кнопка
  **«Выбрать таблицу…»** (`OpenFileDialog`, фильтр `*.xlsx`), путь сохраняется в
  `AppSettings.ParameterTableFilePath` и загружается при открытии окна; ошибка чтения — в строке
  состояния, таблица не загружена.
- Блок «Код по классификатору»: `ComboBox` с кодами из сопоставленных пар (`CodeMatched`) и кодами
  элементов без пары, отсортированными Ordinal; подпись `код — описание` (`описание` из таблицы, если
  есть). При новом сравнении список перестраивается, выбранный код сохраняется, если он ещё есть,
  иначе выбирается первый.
- Таблица: статичные столбцы **Статус** (цветом: «Есть изменения (N)» / «Без изменений» у пар,
  «Только в старой» / «Только в новой» у элементов без пары), **Категория** (пустая — «(без
  категории)»), **Имя**, **Семейство**, **Тип**, **Уровень**; далее
  динамические столбцы по обязательным параметрам кода в
  порядке первого появления в таблице (вычисляемые Объем/Объём/Площадь/Длина/Высота не входят).
  Строки — пары, чей `Code` равен выбранному коду (`OrdinalIgnoreCase`), и элементы без пары с этим
  кодом; при их отсутствии — пустое состояние «Нет элементов с кодом …». Ячейка пары: значение, если
  оно одинаково в обеих моделях; `было → стало` (пустое — «—»), подсветка акцентным цветом при
  изменении; полный тултип «старая: … / новая: …». Ячейка элемента без пары показывает значение из
  его модели, тултип — «старая: …» или «новая: …». Таблица — `FilterableTableStyle`, зебра
  (`AlternationCount=2` + `AlternatingRowBackground`), первые шесть столбцов заморожены
  (`FrozenColumnCount = 6`; в WPF XAML-атрибут коэрсится до появления колонок, значение ставится в
  code-behind после `InitializeComponent`), ширина динамических столбцов — Auto (длинные имена
  параметров Demo_* не обрезаются), по горизонтали прокручиваются только параметры. Чтение .xlsx — в
  фоне (`Task.Run`, Revit API не нужен), UI обновляется через `Dispatcher`.
- Фильтры колонок (`TableFiltering`): `FilterPath` есть у всех шести статичных столбцов (у
  «Категории» — `ValuesOnly="True"`); у динамического столбца параметра путь задаёт code-behind:
  `Cells[N].DisplayText` — платформа читает вложенный путь с индексатором. Динамический столбец
  `Demo_Тип помещения` помечается `TableFiltering.SetValuesOnly(column, true)`: значение условия
  выбирается из списка, а не вводится текстом — перечень типов помещения небольшой. `TableFiltering.CounterTarget`
  над таблицей показывает «Показано X из Y». Платформа перестраивает фильтры при изменении набора
  колонок: пересозданные динамические столбцы получают пустой фильтр, фильтры сохранившихся столбцов
  остаются. Пустая область таблицы под фильтрами — «Ничего не найдено по заданным фильтрам».
- Кнопки действий: **«Выделить в старой»**, **«Выделить в новой»** — отмеченные строки, иначе все
  строки, **видимые под фильтрами** (через существующий `ModelSelectionService`; активация целевой
  модели, без перехода к элементу). У элемента без пары недостающая сторона пропускается (id `0`);
  кнопки недоступны, если строк нет.
- Пустые состояния: «Выполните сравнение…», «Сопоставленных кодов нет — сравните модели с
  одинаковым кодом классификатора», «Выберите таблицу параметров…», «В таблице нет обязательных
  параметров для кода …», «Различий по обязательным параметрам нет» (строки есть, изменений нет —
  строки показываются со статусом «Без изменений»; сообщение-подсказка в статусной строке),
  «Ничего не найдено по заданным фильтрам» (строки есть, но их скрыли фильтры колонок).
- Строка состояния (`StatusMessageBar`): итог выбранного кода («Код 12.03: элементов 120, с
  изменениями 15»; при наличии элементов без пары — «…; только в старой 3, только в новой 2»),
  ошибки чтения таблицы/параметров, результат выделения (`IsBusy` на время чтения).

### Контракты Core (дополнение)

`Comparison/MatchedElementPair`:

```csharp
public sealed class MatchedElementPair
{
    public MatchedElementPair(ElementSnapshot original, ElementSnapshot modified);
    public ElementSnapshot Original { get; }
    public ElementSnapshot Modified { get; }
    public string UniqueId { get; }             // Original.UniqueId
    public long OriginalElementId { get; }
    public long ModifiedElementId { get; }
    public string OriginalCode { get; }         // Original.ClassificationCode
    public string ModifiedCode { get; }         // Modified.ClassificationCode
    public bool CodeMatched { get; }            // оба кода непустые и равны OrdinalIgnoreCase
    public string Code { get; }                 // ModifiedCode
}
```

`Comparison/ComparisonReport` — новый параметр конструктора и свойство:
`IReadOnlyList<MatchedElementPair> MatchedPairs` (все сопоставленные пары, не только расхождения).
Порядок детерминирован: категория → семейство → тип → имя → UniqueId (Ordinal; поля **новой**
модели — та же конвенция, что у `ComparisonRow`). `ComparisonReport.Empty`
содержит пустой список. `ComparisonSummary.MatchedCount` = `MatchedPairs.Count` (существующие тесты
согласованности сохраняются).

`Classification/` — **копия** читалки таблицы из `BimContour.Revit.CodeSchedules.Core/Classification/**` (модули не ссылаются на
чужие Core; копия допустима, прецеденты в репозитории): `ClassifierFieldState`, `ClassifierRow`, `ClassifierTable`,
`ClassifierTableReader` (+ `ClassifierTableReader.Parse.cs`) в namespace `BimContour.Revit.ModelComparer.Core.Classification`.
В `.Core.csproj` добавить `DocumentFormat.OpenXml` 2.20.0.

`Parameters/ParameterRequirementTable`:

```csharp
public sealed class ParameterRequirement
{
    public string Code { get; }
    public string Description { get; }               // первое непустое «Описание по классификатору»
    public IReadOnlyList<string> Parameters { get; }  // порядок первого появления в таблице
}

public sealed class ParameterRequirementTable
{
    public ParameterRequirementTable(ClassifierTable table);
    public IReadOnlyList<string> Codes { get; }       // отсортированы Ordinal
    public bool TryGet(string code, out ParameterRequirement requirement); // код OrdinalIgnoreCase
    public IReadOnlyList<string> RequiredParametersOf(string code);
    public string DescriptionOf(string code);         // пусто, если кода нет
}
```

Обязательные параметры кода = union `ClassifierFieldState.Name` с `Checked == true` по всем строкам таблицы с
этим кодом; вычисляемые (`Объем`, `Объём`, `Площадь`, `Длина`, `Высота` — OrdinalIgnoreCase) исключены.

`Parameters/ElementParameterValues`:

```csharp
public sealed class ElementParameterValues
{
    public ElementParameterValues(long elementId, IReadOnlyDictionary<string, string> values);
    public long ElementId { get; }
    public string ValueOf(string parameterName);      // trim, отсутствующий — ""
}
```

`Parameters/ParameterComparisonValue`, `ParameterComparisonRow`, `ParameterComparisonReport`,
`RequiredParameterComparer`:

```csharp
public sealed class ParameterComparisonValue
{
    public string ParameterName { get; }
    public string OriginalValue { get; }              // trim, "" — пусто
    public string ModifiedValue { get; }
    public bool IsChanged { get; }                    // OriginalValue != ModifiedValue (Ordinal)
}

public sealed class ParameterComparisonRow
{
    // строка сопоставленной пары или элемента без пары
    public ParameterComparisonRow(MatchedElementPair pair, IReadOnlyList<ParameterComparisonValue> values);
    public ParameterComparisonRow(ComparisonRow oneSided, IReadOnlyList<ParameterComparisonValue> values);
    public MatchedElementPair? Pair { get; }                  // null у элемента без пары
    public ComparisonRow? OneSided { get; }                   // null у пары; OnlyInOriginal/OnlyInModified
    public IReadOnlyList<ParameterComparisonValue> Values { get; } // в порядке parameterNames
    public bool IsMatchedPair { get; }
    public bool IsOnlyInOriginal { get; }
    public bool IsOnlyInModified { get; }
    public ElementSnapshot DisplayElement { get; }            // Modified пары / существующая сторона
    public long OriginalElementId { get; }                    // 0, если элемента нет в старой модели
    public long ModifiedElementId { get; }                    // 0, если элемента нет в новой модели
    public bool HasChanges { get; }
    public int ChangedCount { get; }
}

public sealed class ParameterComparisonReport
{
    public string Code { get; }
    public IReadOnlyList<string> ParameterNames { get; }
    public IReadOnlyList<ParameterComparisonRow> Rows { get; } // пары, затем элементы без пары
    public int RowsWithChanges { get; }
    public int OnlyInOriginalCount { get; }                   // строки «Только в старой»
    public int OnlyInModifiedCount { get; }                   // строки «Только в новой»
}

public sealed class RequiredParameterComparer
{
    public ParameterComparisonReport Compare(
        string code,
        IReadOnlyList<string> parameterNames,
        IReadOnlyList<MatchedElementPair> pairs,
        IReadOnlyDictionary<long, ElementParameterValues> originalValues,
        IReadOnlyDictionary<long, ElementParameterValues> modifiedValues);   // без элементов без пары

    public ParameterComparisonReport Compare(
        string code,
        IReadOnlyList<string> parameterNames,
        IReadOnlyList<MatchedElementPair> pairs,
        IReadOnlyList<ComparisonRow> oneSidedRows,
        IReadOnlyDictionary<long, ElementParameterValues> originalValues,
        IReadOnlyDictionary<long, ElementParameterValues> modifiedValues);
}
```

Параметр без записи в словаре значения считается пустым; сравнение значений — Ordinal после trim
(регистр значим); оба пустых не меняются. Null-аргументы → `ArgumentNullException`.
Односторонняя строка требует `ComparisonRow` с `Kind` = `OnlyInOriginal`/`OnlyInModified` (иначе
`ArgumentException`); её значения читаются из существующей стороны и записываются одинаковыми в обе
стороны, поэтому `HasChanges == false` и `RowsWithChanges` такие строки не увеличивают.

### Контракты Revit-слоя (дополнение)

- `DocumentCatalogService.FindOpenDocument(UIApplication, string documentKey)` — открытый документ по
  `DocumentIdentity.Key` или `null` (общий резолв для чтения параметров, без активации).
- `Services/ModelParameterReader` — ctor `(ILogger<ModelParameterReader>)`;
  `IReadOnlyDictionary<long, ElementParameterValues> Read(UIApplication uiApplication,
  string documentKey, IReadOnlyList<long> elementIds, IReadOnlyList<string> parameterNames)`:
  читает только существующие элементы выбранного документа (без активации, без транзакций); id
  `<= 0` и нечитаемые пропускаются; отсутствующий документ → `InvalidOperationException` с понятным
  текстом; значение — текстовый параметр `AsString`, иначе `AsValueString` (ElementId — id текстом),
  trim, пустое = ""; best-effort, исключение по элементу не роняет чтение. Вызывается на Revit-потоке.

### Контракты UI (дополнение)

- `ViewModels/ParametersTabViewModel` — ctor `(ModelParameterReader, RevitTaskExecutor,
  ModelSelectionService, ILogger<ParametersTabViewModel>)`; методы `Attach(UIApplication)`,
  `AttachTableFilter(TableFilterController)`, `ShowReport(ComparisonRunResult)`, `Clear()`,
  `ApplySettings(AppSettings)`, `ApplyTo(AppSettings)`,
  `SetSelectedRows(IReadOnlyList<ParameterRowViewModel>)`; свойства `string TableFilePath`,
  `ObservableCollection<CodeOption> Codes`, `CodeOption? SelectedCode`,
  `BulkObservableCollection<ParameterRowViewModel> AllRows` (все строки кода),
  `ICollectionView Rows` (фильтрованный вид — он биндится в таблицу),
  `IReadOnlyList<string> ParameterNames`, `bool IsBusy`, `bool HasReport`, `bool IsEmpty`,
  `string EmptyMessage`, `string StatusMessage`, `bool IsError`, `string SelectionMessage`,
  `bool IsSelectionError`; команды `BrowseTableCommand`, `SelectInOriginalCommand`,
  `SelectInNewCommand`; событие `event Action? ParameterColumnsChanged` (View перестраивает
  динамические столбцы). `_pairs` хранит пары своих моделей, `_oneSidedRows` — строки
  `OnlyInOriginal`/`OnlyInModified` своих моделей; коды списка — union кодов пар и элементов без пары.
  `EmptyMessage` вычисляется из фильтрованного вида и «уведомления запроса строк» (чтение, нет
  элементов у кода, нет помещений, ошибка чтения), поэтому смена фильтра или отложенный `Changed`
  не затирает сообщение об ошибке; смена фильтра обновляет пустое состояние через `AttachTableFilter`.
- `ViewModels/CodeOption` — `string Code`, `string Description`, `string DisplayText`
  (`код` или `код — описание`).
- `ViewModels/ParameterRowViewModel` — статичные поля отображаемого элемента (`Name`, `FamilyName`,
  `TypeName`, `LevelName`; `DisplayElement` строки), `StatusLabel` («Есть изменения (N)» / «Без
  изменений» у пары, «Только в старой» / «Только в новой» у элемента без пары), `StatusBrush`,
  `IReadOnlyList<ParameterCellViewModel> Cells` (порядок = `ParameterNames`),
  `OriginalElementId`/`ModifiedElementId` (`0` у недостающей стороны); `ParameterCellViewModel` —
  `DisplayText`, `IsChanged`, `ToolTip`, `OneSidedSide` (сторона элемента без пары; у пары `null`).
- `Views/ParametersTabView` (+ code-behind) — динамические `DataGridTextColumn` создаются в
  code-behind по событию `ParameterColumnsChanged`; статичные столбцы размечены в XAML; зебра,
  `FilterableTableStyle` с фильтрами (`FilterPath` статичных столбцов в XAML, у динамических —
  `Cells[N].DisplayText` в code-behind), счётчик «Показано X из Y», `FrozenColumnCount = 6`.
- `CompareTabViewModel` — ctor получает `ParametersTabViewModel`; после успешного прогона
  вызывает `ParametersTab.ShowReport(result)` (вместе с Results/Dashboard).
- `MainViewModel` — свойство `ParametersTab`, ctor получает `ParametersTabViewModel`;
  `Initialize` делает `Attach`; `CollectSettings`/`Initialize` применяют настройки вкладки.
- `MainView` — четвёртая вкладка **«Параметры»** (иконка `TabParameters16.png`).
- `AppSettings` — `string ParameterTableFilePath` (дефолт `""`).
- `docs-for-user/05. Параметры.md` + строка «Параметры» в таблице вкладок `01. Начало работы.md`.

### Помещения и итоги по площади (дополнение)

Помещения в таблице — **блок без кода** (в колонке кода стоит TRUE): их обязательные параметры
задаются строками таблицы с категорией «Помещения». Поэтому:

- В списке кодов вкладки «Параметры» добавляется специальный пункт **«Помещения (без кода)»**, если в
  сравнении есть сопоставленные пары помещений (`ElementSnapshot.IsRoom`) или помещения без пары.
  Строки — все сопоставленные пары помещений и помещения без пары (код не требуется); столбцы
  обязательных параметров — union отмеченных галочками параметров строк таблицы **без кода** с
  категорией помещений (категория берётся из строки или из элемента без пары, например «Помещения»);
  вычисляемые параметры исключены; порядок — первого появления. Для этого пункта таблица работает и
  без выбранного .xlsx (только статичные столбцы и итог по площади) — со строкой состояния «Таблица
  не выбрана — показаны только площади помещений».
- В конце таблицы — **итог по площади помещений** для выбранного кода, если среди его строк есть
  помещения, и для пункта «Помещения»: сумма площадей помещений старой и новой моделей по
  сопоставленным парам, разница и количество пар. Площадь — встроенный `ROOM_AREA` (`Room.Area` /
  параметр), переводится в м². Формат строки итога:
  «Итого площадь помещений: старая — 1 234,5 м², новая — 1 240,2 м², разница +5,7 м² (помещений: 120)».
  Если площади не прочитались ни у одной пары — итог скрыт.

#### Контракты (дополнение)

- `Comparison/ElementSnapshot` — новое свойство `bool IsRoom { get; }`, необязательный параметр
  конструктора в конце `bool isRoom = false` (существующие вызовы не меняются). `ModelSnapshotReader`
  передаёт `isRoom: element is Room` (`Autodesk.Revit.DB.Architecture.Room`).
- `Parameters/ParameterRequirementTable` — новый метод
  `IReadOnlyList<string> RequiredParametersOfCategory(string? categoryName)`: union отмеченных
  не-вычисляемых параметров строк таблицы с `ClassifierRow.Code is null` и указанной категорией
  (`OrdinalIgnoreCase`), порядок первого появления; неизвестная категория → пустой список. Плюс
  свойство `IReadOnlyList<string> Categories` — категории code-less строк, Ordinal.
- `Parameters/AreaTotals`:
  ```csharp
  public sealed class AreaTotals
  {
      public static AreaTotals Sum(
          IReadOnlyList<MatchedElementPair> pairs,
          IReadOnlyDictionary<long, double> originalSquareMeters,
          IReadOnlyDictionary<long, double> modifiedSquareMeters);
      public int RoomCount { get; }                 // пары, где есть помещение
      public int OriginalRoomCount { get; }         // пары с прочитанной площадью старой модели
      public int ModifiedRoomCount { get; }
      public double OriginalSquareMeters { get; }
      public double ModifiedSquareMeters { get; }
      public double DifferenceSquareMeters { get; } // новая − старая
      public bool HasValues { get; }                // хотя бы одна площадь прочитана
  }
  ```
  Учитываются пары, где `Modified.IsRoom || Original.IsRoom`; отсутствующая площадь = 0,
  null-аргументы → `ArgumentNullException`.
- `Services/ModelParameterReader.ReadRoomAreas(UIApplication, string documentKey,
  IReadOnlyList<long> elementIds)` → `IReadOnlyDictionary<long, double>` в **м²**: только элементы
  `Room` (`id > 0`, существующие), `ROOM_AREA` → `AsDouble()` (внутренние ft²) →
  `UnitUtils.ConvertFromInternalUnits(..., UnitTypeId.SquareMeters)`; best-effort по элементу;
  документ не найден → `InvalidOperationException`. Вызывается на Revit-потоке.
- `ViewModels/CodeOption` — свойство `bool IsRoomCategory` (необязательный параметр конструктора в
  конце `bool isRoomCategory = false`); для пункта помещений `DisplayText` = «Помещения (без кода)».
- `ViewModels/ParametersTabViewModel` — `_pairs` хранит **все** `MatchedPairs` (не только с совпавшим
  кодом), `_oneSidedRows` — строки `OnlyInOriginal`/`OnlyInModified`; список кодов — коды пар + коды
  элементов без пары + пункт помещений; строки режима помещений — пары `Modified.IsRoom` и элементы
  без пары с `IsRoom`; для нормального кода — пары с этим кодом и элементы без пары с этим кодом;
  новые свойства `bool HasAreaTotals` и `string AreaTotalsText`; площади читаются в том же
  `RevitTaskExecutor.Post`, что и параметры (для пар-помещений), `AreaTotals.Sum` — Core; если
  таблицы нет в режиме помещений, строки показываются с пустым набором динамических столбцов и итогом
  по площади.
- `Views/ParametersTabView` — под таблицей блок «Итого площадь помещений» (виден по
  `HasAreaTotals`, текст `AreaTotalsText`), таблица и остальное без изменений.
- `docs-for-user/05. Параметры.md` — раздел «Помещения и итоги по площади»; `docs/modules.md` —
  упоминание итогов.

### Элементы без пары (дополнение)

Вкладка показывает не только сопоставленные пары: в неё попадают и элементы, которые есть только в
одной модели, — строки отчёта `ComparisonRow` со статусом `OnlyInOriginal`/`OnlyInModified`:

- для обычного кода — элементы, чей непустой код равен выбранному (`OrdinalIgnoreCase`); коды таких
  элементов добавляются в список кодов, иначе их нельзя выбрать;
- для пункта «Помещения (без кода)» — элементы с `ElementSnapshot.IsRoom`;
- элементы связей (`ComparisonRow.IsFromLink`) отбрасываются, как и пары связей;
- значения обязательных параметров читаются из единственной модели, где элемент есть, тем же
  `ModelParameterReader.Read`; в ячейках — значение без «было → стало», строка не считается изменённой;
- статус строки — «Только в старой»/«Только в новой» (у пары остаются «Без изменений»/«Есть
  изменения (N)»);
- строка состояния дополняется счётчиками `OnlyInOriginalCount`/`OnlyInModifiedCount`, когда они
  есть; итог по площади по-прежнему считается по сопоставленным парам;
- «Выделить в старой/новой» пропускает недостающую сторону (id `0`).

Контракты Core — `ParameterComparisonRow` (второй конструктор, `Pair`/`OneSided`, флаги,
`DisplayElement`, `OriginalElementId`/`ModifiedElementId`), `ParameterComparisonReport`
(`OnlyInOriginalCount`/`OnlyInModifiedCount`; `Rows` = пары, затем элементы без пары),
`RequiredParameterComparer.Compare` с `IReadOnlyList<ComparisonRow> oneSidedRows` (см. контракты
параметров выше). Тесты — `RequiredParameterComparerTests` (порядок строк, чтение из имеющейся
стороны, счётчики, null/непарная строка в списке) и `ParameterComparisonRowTests` (флаги, отображаемый
элемент, id, валидация конструкторов).

## Сравнение элементов загруженных связей (дополнение)

Галочка **«Учитывать элементы из загруженных связей»** на вкладке «Сравнение» расширяет снимок каждой модели элементами её загруженных связанных RVT-моделей.
Элементы связей участвуют в сопоставлении, в статусах кода, в сводке, в дашборде и в таблице результатов.
В таблице результатов появляется колонка **«Связь»**.

### Правила

- Источник — тип связи (`RevitLinkType`): несколько `RevitLinkInstance` одного типа делят один связанный документ, элементы читаются один раз на тип.
- Читаются только загруженные связи (`RevitLinkType.IsLoaded` и `RevitLinkInstance.GetLinkDocument() != null`).
  Выгруженная связь попадает в `LinkSnapshotInfo` с `IsLoaded = false` и не читается, её элементы в отчёт не входят.
- Читаются только прямые связи документа: вложенные связи (связи внутри связанного документа) не обходятся.
- Категории, тип и параметр кода связанного документа читаются по его собственным настройкам.
- **Идентичность связи между версиями** — имя типа связи (`RevitLinkType.Name`, колонка «Имя связи» в «Управлении связями»), без учёта регистра и пробелов по краям: `SourceKey = name.Trim().ToUpperInvariant()`.
  Переименованная между версиями связь даёт строки «только в старой» и «только в новой» для всех своих элементов.
- `SourceName` элемента связи — имя связи без изменений; у элемента своей модели `SourceKey` и `SourceName` пусты, `IsFromLink == false`.
- Ключ сопоставления Core — пара `(SourceKey, UniqueId)`.
  Элемент своей модели не сопоставляется с элементом связи, элементы разных связей между собой не сопоставляются.
  Пустой `UniqueId` не сопоставляется, как и раньше.
- Стороны пары обязаны иметь одинаковый `SourceKey`; `ComparisonRow` и `MatchedElementPair` бросают `ArgumentException` при расхождении.
- Порядок строк: статус, затем `SourceKey` (Ordinal, пустой первым — элементы своих моделей раньше связей), затем категория, семейство, тип, `UniqueId`; у пар — `SourceKey`, категория, семейство, тип, имя, `UniqueId` (Ordinal).
- Счётчики `ComparisonSummary` и `CategoryComparison` включают элементы связей; отдельной разбивки по источникам нет.
- Выделение в Revit действует только на элементы своих моделей: `SetElementIds` адресует id своего документа, id связанного документа в нём недействительны.
  Кнопки и двойной клик пропускают строки связей и сообщают их число; когда выделять нечего, кроме связей, выводится сообщение о недоступности выделения.
  Кнопки категории в дашборде доступны, только когда в категории есть элементы своей модели.
- Вкладка «Параметры» работает только по элементам своих моделей: пары и элементы без пары из связей отфильтровываются (`Modified.IsFromLink` у пары, `ComparisonRow.IsFromLink` у строки), `MatchedPairs` и `Rows` в отчёте остаются полными.
- Галочка сохраняется в `AppSettings.IncludeLinkedElements` (по умолчанию `false`).
- После прогона с галочкой блок сводки вкладки «Сравнение» и дашборд показывают строку `LinkSummaryText.Format(...)`.

### Контракты Core

`Comparison/ElementSnapshot` — новые необязательные параметры в конце конструктора `string? sourceKey = null, string? sourceName = null` и свойства:

```csharp
public string SourceKey { get; }   // "" — элемент своей модели; идентичность связи для сопоставления
public string SourceName { get; }  // "" — элемент своей модели; имя связи для отображения
public bool IsFromLink { get; }    // SourceKey.Length > 0
```

`SourceKey` и `SourceName` обрезаются по краям.

`Comparison/ModelComparator` — сопоставление по `(SourceKey, UniqueId)`; `ComparisonRow` получает свойства `SourceKey`, `SourceName`, `IsFromLink` (взяты у существующей стороны: у `Modified`, иначе у `Original`); `MatchedElementPair` — те же свойства (сторона `Original`).

### Контракты Revit-слоя

`Models/LinkSnapshotInfo`:

```csharp
public sealed class LinkSnapshotInfo
{
    public LinkSnapshotInfo(string sourceKey, string name, bool isLoaded, int elementCount);
    public string SourceKey { get; }     // name.Trim().ToUpperInvariant()
    public string Name { get; }          // имя связи для отображения
    public bool IsLoaded { get; }
    public int ElementCount { get; }     // прочитано элементов; 0 у выгруженной связи
}
```

`Models/SnapshotReadResult`:

```csharp
public sealed class SnapshotReadResult
{
    public SnapshotReadResult(IReadOnlyList<ElementSnapshot> elements, IReadOnlyList<LinkSnapshotInfo> links);
    public IReadOnlyList<ElementSnapshot> Elements { get; }
    public IReadOnlyList<LinkSnapshotInfo> Links { get; } // связи документа: загруженные и выгруженные, в порядке обхода
}
```

`Models/LinkSummaryText`:

```csharp
public static class LinkSummaryText
{
    public static string Format(IReadOnlyList<LinkSnapshotInfo> originalLinks, IReadOnlyList<LinkSnapshotInfo> modifiedLinks);
}
```

Формат: `"Связи: старая — загружено {A} из {B}, элементов {C}; новая — загружено {D} из {E}, элементов {F}."`;
при наличии выгруженных связей вместо точки — `"; выгруженные связи пропущены: {N}."`.
Когда в обеих моделях связей нет: `"Связи включены, но связанных моделей в документах нет."`.

`Models/ComparisonRunResult` — новые параметры конструктора в конце: `bool includeLinkedElements = false, IReadOnlyList<LinkSnapshotInfo>? originalLinks = null, IReadOnlyList<LinkSnapshotInfo>? modifiedLinks = null`; свойства `IncludeLinkedElements`, `OriginalLinks`, `ModifiedLinks` (пустой список, когда списки не переданы).

`Services/ModelSnapshotReader` — новый метод:

```csharp
public SnapshotReadResult ReadWithLinks(
    Document document,
    string codeParameterName,
    bool includeLinkedElements,
    Action<string, int, int>? progress = null);
```

`Read(document, codeParameterName, progress)` (только своя модель) сохраняется.
`ReadWithLinks` читает свою модель через `Read`, затем при `includeLinkedElements` — каждый загруженный связанный документ через `Read(linkDocument, ...)`, помечая снимки источником.
Ошибка чтения отдельной связи логируется и не роняет прогон.
Список `Links` содержит все найденные связи с разрешимым типом: загруженные с числом прочитанных элементов и выгруженные с нулём.
Связь с неположительным id типа (R22/R23 усекают большие id) адресовать нельзя — она пропускается с предупреждением в лог и в `Links` не попадает.

`Services/ModelComparisonService.Compare` — сигнатура:

```csharp
public ComparisonRunResult Compare(
    UIApplication uiApplication,
    string originalDocumentKey,
    string modifiedDocumentKey,
    string codeParameterName,
    bool includeLinkedElements,
    Action<string, int, int>? progress = null);
```

Фазы прогресса и тексты ошибок сохраняются; результат несёт списки связей и флаг.

### Контракты UI (дополнение)

- `ViewModels/CompareTabViewModel` — свойство `bool IncludeLinkedElements` (читается и пишется в `AppSettings.IncludeLinkedElements` через `ApplySettings`/`ApplyTo`), `string LinksSummary`; флаг передаётся в `ModelComparisonService.Compare`.
  Строка `LinksSummary` заполняется из `LinkSummaryText.Format` после успешного прогона с галочкой и очищается при новом прогоне и ошибке.
- `Views/CompareTabView` — в блоке «Шаг 2. Что сравнивать» чекбокс **«Учитывать элементы из загруженных связей»** с `(i)`-подсказкой; в блоке сводки — строка `LinksSummary`, видимая когда она непустая.
- `ViewModels/ResultRowViewModel` — `bool IsFromLink`, `string SourceLabel` («—» у элемента своей модели, иначе имя связи).
- `Views/ResultsTabView` — колонка **«Связь»** (`FilterPath="SourceLabel"`, `ValuesOnly="True"`, ширина 110) после «Статус».
- `ViewModels/ResultsTabViewModel` — `CollectIds` берёт только элементы своей модели; `SelectInOriginal`, `SelectInNew` и `SelectRow` пропускают строки связей, считают пропущенные и добавляют к сообщению `" Пропущено элементов из связей: {N}."`; когда на стороне есть только элементы связей — сообщение о недоступности выделения.
- `ViewModels/DashboardTabViewModel` — `string LinksSummary` с признаком видимости; выделение по карточкам и по категориям только своей модели, пропущенные элементы связей сообщаются; `CategorySummaryRowViewModel` получает `originalSelectionCount` и `modifiedSelectionCount` (считаются по строкам без связей), счётчики таблицы остаются общими.
- `Views/DashboardTabView` — строка `LinksSummary` под карточками.
- `ViewModels/ParametersTabViewModel` — `_pairs` отбрасывает пары с `Modified.IsFromLink`. Строки: `AllRows` (все строки кода) + `Rows` (`ICollectionView` — фильтрованный вид, он биндится в таблицу); `AttachTableFilter(TableFilterController)` обновляет пустое состояние по `Changed` (новый контроллер заменяет подписку); `GetActionRows` без отмеченных строк берёт видимые под фильтрами, и когда фильтры скрыли всё — сообщение «Фильтры скрыли все строки — выделять нечего.»
- `Views/ParametersTabView` — `FilterableTableStyle` + `TableFiltering.CounterTarget`; `FilterPath` статичных столбцов в XAML, у динамического столбца параметра — `TableFiltering.SetFilterPath(column, $"Cells[{index}].DisplayText")` в code-behind; DataContextChanged привязывает контроллер фильтров (`TableFiltering.EnsureController`).

### Тесты Core (`tests/BimContour.Revit.ModelComparer.Core.Tests`)

- элементы своей модели и связи с одинаковым `UniqueId` не сопоставляются;
- одинаковые пары `(SourceKey, UniqueId)` сопоставляются, разные связи не сопоставляются;
- связь, отсутствующая в новой модели, даёт строки «только в старой» для всех её элементов;
- `ComparisonRow.SourceKey`, `SourceName`, `IsFromLink` и `MatchedElementPair` несут источник;
- порядок строк и пар детерминирован: свои модели раньше связей, связи — по `SourceKey` Ordinal;
- `CategoryComparison` и `ComparisonSummary` учитывают элементы связей;
- `LinkSnapshotInfo` и `LinkSummaryText` проверяются в Revit-слое вручную в Revit (юнит-тестов модуля нет).

### Документация

`docs-for-user/01. Начало работы.md`, `02. Сравнение.md`, `03. Дашборд.md`, `04. Результаты.md`, `05. Параметры.md`; раздел модуля в `docs/modules.md`.

## Проверка персистентности геометрии (дополнение)

Кнопка **«Сравнить модели»** дополнительно проверяет, **изменилась ли геометрия** сопоставленных
элементов. Проверка не зависит от кода и параметров: меняется параметр, который не влияет на форму, —
строки нет; меняется форма при тех же параметрах — строка есть. Чтение геометрии выполняется в том же
проходе снимка, что и остальные поля, и управляется галочкой **«Проверять геометрию»**
(`AppSettings.IncludeGeometry`, по умолчанию включена).

### Отпечаток геометрии

`ElementGeometry` — два числа, описывающие форму элемента в модели:

- **габариты** (`GeometryBounds`, миллиметры) — объединённый бокс всех солидов элемента; для семейства
  солиды берутся из `GeometryInstance.GetSymbolGeometry()` и переводятся в координаты модели
  трансформом экземпляра, поэтому изменение типоразмера, положения и поворота видно;
- **объём** (м³) — сумма `Solid.Volume` всех солидов; ловит изменение формы внутри неизменных габаритов
  (проём, вырез, смена сечения).

Кривые и вершины мешей расширяют габариты (линейные элементы сравниваются хотя бы по габаритам).
Солиды, кривые и меши собираются рекурсивно; `GeometryInstance` раскрывается символьной геометрией.
`ElementGeometry.None` — геометрия прочитана, но её содержимое пусто; `null` — геометрия не
читалась, отсутствует или не прочиталась.

### Правила сравнения (`GeometryComparer`)

| Ситуация | Состояние |
|---|---|
| отпечаток хотя бы одной стороны `null` | `Unavailable` («нет данных») |
| обе стороны `None` | `Equal` |
| одна сторона `None`, другая — с геометрией | `Changed` |
| любая из шести координат габаритов разошлась больше чем на **1 мм** | `Changed` |
| объём разошёлся больше чем на **0,1 %** большего из двух (не менее 1 мм³) | `Changed` |
| иначе | `Equal` |

Состояния считаются по каждой сопоставленной паре: `GeometryChangedCount + GeometryEqualCount +
GeometryUnavailableCount = MatchedCount`. Допуск габаритов передаётся параметром
`ModelComparator.Compare(..., geometryToleranceMillimeters)`; объёмный допуск относительный и от него
не зависит.

### Отчёт

- Изменение геометрии — **отдельный статус** `ComparisonRowKind.GeometryChanged` («Геометрия
  изменилась») и отдельная строка отчёта. Пара, у которой изменились и код, и геометрия, попадает в
  отчёт **дважды** — по строке на каждое расхождение; `DifferenceCount` — сумма шести статусов.
- Строки геометрии идут последними (после кодовых), внутри — тот же порядок: источник, категория,
  семейство, тип, `UniqueId`.
- `CategoryComparison.GeometryChangedCount` — пары категории (новой стороны) с изменённой геометрией;
  `CategoryComparison.DifferenceCount` включает их, поэтому категория с одними геометрическими
  расхождениями видна в таблице дашборда.
- Сводка (`ComparisonSummaryText`) дополнена счётчиком `геометрия изменилась: {F}`.

### Интерфейс

- **«Сравнение»**: чекбокс «Проверять геометрию» с `(i)`-подсказкой; флаг сохраняется в настройках.
- **«Дашборд»**: карточка «Геометрия изменилась» с кнопками «В старой» / «В новой»; строка «Геометрия:
  без изменений — X · нет данных — Y»; диаграммы «Расхождения по видам» и «Геометрия» (`OxyPlot`,
  `ComparisonChartFactory`); колонка «Геометрия изменилась» в таблице категорий.
- **«Результаты»**: статус «Геометрия изменилась» (свой цвет) и колонка «Объём, м³» («было → стало»)
  у геометрических строк.
- При выключенной галочке блок и диаграмма геометрии на дашборде скрыты, строк геометрии нет, все
  сопоставленные пары считаются `Unavailable` (счётчик нечитанной геометрии).
- Элементы загруженных связей читаются с геометрией так же, как свои; выделение в Revit их, как и
  раньше, пропускает.

### Производительность и отказоустойчивость

- Геометрия — самый дорогой шаг прогона: `get_Geometry` и разбор символьной геометрии семейств. Прогон
  идёт под окном прогресса, счётчики элементов обновляются раз в 1000 элементов.
- Ошибка чтения геометрии одного элемента логируется и даёт `null` («нет данных»), прогон не падает;
  элемент остаётся в сравнении кода и в таблице результатов.
- Транзакции не открываются, модель не меняется.

## Файлы и владение

| Область | Файлы |
|---|---|
| Lead (`lead`) | `docs/specs/ModelComparer.md`, каркас модуля и общая обвязка (`BimContour.Revit.ModelComparer.csproj`, `Constants.cs`, `Host.cs`, `ModelComparerPlugin.cs`, `Commands/`, `Models/AppSettings.cs`, `ViewModels/MainViewModel.cs`, `ViewModels/CompareTabViewModel.cs`, `Views/MainView.xaml(.cs)`, `icons.json`, `Resources/Icons/**`), `BimContour.Revit.slnx`, `template/src/BimContour.Revit.Host/BimContour.Revit.Host.csproj`, `Makefile`, `docs/modules.md` |
| core-parameters | `src/BimContour.Revit.ModelComparer.Core/**` (`Classification/**` — копия читалки, `Parameters/**`, `Comparison/MatchedElementPair.cs`, `Comparison/ComparisonReport.cs`, `Comparison/ModelComparator.cs`, `.csproj`), `tests/BimContour.Revit.ModelComparer.Core.Tests/**` |
| core-area | `src/BimContour.Revit.ModelComparer.Core/Comparison/ElementSnapshot.cs`, `Parameters/ParameterRequirementTable.cs`, новый `Parameters/AreaTotals.cs`, `tests/BimContour.Revit.ModelComparer.Core.Tests/**` |
| revit-params | `src/BimContour.Revit.ModelComparer/Services/ModelParameterReader.cs` (включая `ReadRoomAreas`), метод `FindOpenDocument` в `Services/DocumentCatalogService.cs`; `isRoom` в `Services/ModelSnapshotReader.cs` (пишет Lead) |
| params-ui | `src/BimContour.Revit.ModelComparer/ViewModels/ParametersTabViewModel.cs`, `ViewModels/ParameterRowViewModel.cs`, `ViewModels/ParameterCellViewModel.cs` (+ `CodeOption`), `Views/ParametersTabView.xaml(.cs)`, `docs-for-user/05. Параметры.md`, строка вкладки в `docs-for-user/01. Начало работы.md` |
| core-qa | независимое ревью/прогон Core-тестов по запросу Lead |

Ранее сделанное (сравнение, дашборд, результаты) остаётся в силе: `Services/**` (кроме нового
читателя и метода каталога), `ViewModels/CompareTabViewModel.cs`/`DashboardTabViewModel.cs`/
`ResultsTabViewModel.cs`/`ResultRowViewModel.cs`/`CategorySummaryRowViewModel.cs`,
`Views/CompareTabView.*`/`DashboardTabView.*`/`ResultsTabView.*`, `Managers/ModelComparerManager.cs`,
`docs-for-user/02–04`.

Модуль **не ссылается** на чужие `*.Core` (seal): только свой `BimContour.Revit.ModelComparer.Core` и
свободные `BimContour.Revit.Ui`/`BimContour.Revit.Abstractions`.

## Правила (из AGENTS.md, критично)

- Revit API — только на Revit-потоке (`RevitTaskExecutor`); UI-коллекции — через `Dispatcher`;
  массовая замена строк — `BulkObservableCollection.ReplaceAll`, `DeferRefresh` не использовать.
- Id — `long`; `ToElement`/`GetElement` только для `id > 0` (R22/R23: отрицательные id из int32).
- Документы сравнивать только по `DocumentIdentity.Key`; обёртку `UIApplication` из контекста
  команды не разыменовывать в WPF-событиях — только на Revit-потоке.
- Nice3point Toolkit/Extensions вместо сырого API, где есть эквивалент (коллектор — во fluent-виде;
  сырой `FilteredElementCollector` с `ElementMulticategoryFilter` допустим — во fluent-обёртке нет
  эквивалента по списку id категорий).
- В модель ничего не писать (ни транзакций, ни параметров, ни видов).
- Таблицы — `FilterableTableStyle` + `TableFiltering.FilterPath`, заголовки строками, ровно одна
  звёздная колонка, фильтруемые колонки с `FilterPath`.
- Core не ссылается на Revit/Ui; `netstandard2.0`.
- Юнит-тесты Core — TUnit (`[Test]`, `await Assert.That(...)`), проект `net10.0` `OutputType=Exe`.

## Приёмка

1. `make build REVIT=24` (и `REVIT=22`) — зелёный; `make test` — зелёный, включая новые Core-тесты
   (пары, все кодовые статусы, trim/ignore-case, порядок строк, категорийные счётчики, формат сводки,
   дубли/пустые UniqueId, элементы без пары в строках параметров, большой синтетический вход).
2. `make icons` — иконки модуля на месте.
3. Ручной smoke в Revit (не автоматизируется, отметить в коммите): два открытых файла модели —
   старая/новая версия; удалённые/добавленные элементы в дашборде и таблице; расхождения кода;
   «Выделить в старой/новой» активирует документ и выделяет нужные элементы, **не переходя к
   элементу**; повторное сравнение обновляет таблицу; «Инструкция» открывается. Для вкладки
   «Параметры»: выбрать ту же таблицу, что у CodeSchedules/ParameterValidator; в списке кодов —
   сопоставленные коды и коды элементов без пары; у кода «12.03» появляются столбцы его обязательных
   параметров из таблицы, у другого кода — свои; изменения значений подсвечены и читаются как
   «было → стало»; элементы без пары в строках кода и в пункте помещений имеют статус «Только в
   старой»/«Только в новой», в ячейках — значение из имеющейся модели; «Выделить в старой/новой»
   выделяет строки, недостающая сторона пропускается; при отсутствии кода в таблице — понятное
   сообщение;
   фильтры колонок: воронка в заголовках постоянных столбцов и столбцов параметров, счётчик
   «Показано X из Y», фильтры постоянных столбцов сохраняются при смене кода, фильтр столбца
   параметра сбрасывается вместе со сменой набора столбцов; выделение без отмеченных строк идёт по
   видимым под фильтрами строкам.
   Помещения: в списке кодов есть пункт «Помещения (без кода)», строки — сопоставленные помещения и
   помещения без пары, столбцы — параметры категории из code-less строк таблицы, внизу — итог по
   площади (суммы старой и новой модели по сопоставленным парам, разница, количество) в м²; при смене
   кода итог пересчитывается/скрывается.
4. Справка `docs-for-user` (включая `05. Параметры.md`) и раздел в `docs/modules.md`; решение по
   `RELEASE_NOTES.md` — не трогать (генерируется из коммитов).
