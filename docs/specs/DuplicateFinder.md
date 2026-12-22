# DuplicateFinder — спецификация

Модуль `BimContour.Revit.DuplicateFinder` (+ `.Core`): поиск **дублей элементов выбранных категорий** — экземпляров, которые стоят «контур в контур» (одни и те же габариты) или на **одной оси** (та же балка, нарисованная с другим уклоном), и дают лишние объёмы в ведомостях, — и **дублей по коду**: родительский элемент и его общий вложенный элемент (shared nested) с тем же кодом классификатора дают две записи в ведомости. v2 проверяет элементы **любых выбранных категорий**; v1 сканировал только двери (`BuiltInCategory.OST_Doors`) и, например, дубли балок не находил. Модуль находит группы, показывает их таблицей, выделяет элементы в модели и умеет удалить выделенные дубли одной транзакцией после подтверждения; правила удаления не позволяют удалить группу целиком.

Зачем: в моделях встречается «элемент в элементе» — два экземпляра в одной точке, контуры совпадают, на глаз незаметно, а в спецификации объём/количество задваивается. Вторая причина — **общий вложенный элемент** родителя с тем же кодом классификатора: в ведомости появляется вторая строка с тем же кодом, даже когда габариты заметно различаются (у родителя есть рама/коробка). Третий случай — **та же балка (колонна, труба), нарисованная ещё раз с другим уклоном**: ось остаётся на месте, а габаритный ящик вырастает на величину уклона и перестаёт совпадать с допуском. Сравнение «по габаритам с допуском» + правило «по оси» + правило «вложенный элемент с кодом родителя» закрывают эти случаи. Поводом для v2 стал случай, когда дубли не были дверями: v1 проверял только двери и не находил дубли балок. Правило «по оси» понадобилось для пары, где та же горизонтальная балка нарисована с другим уклоном и габариты расходятся; правило по габаритам такую пару не ловит.

## UX

Окно `MainView` (`PluginWindow`, 2 вкладки, кнопка «Инструкция» из `PluginMainViewModelBase`). Немодальное, Fluent-тема, размер/ширины колонок персистятся (`UiSettings`).

### Вкладка «Проверка»

Три шага.

- **Шаг 1 «Категории элементов»**: кнопка **«Выбрать категории…»** открывает модальный `Views/CategoriesDialog` — список категорий документа с поиском по имени и флажками (кнопки «ОК»/«Отмена»). Список даёт `Services/CategoryCatalog`; в нём только модельные категории, у которых в документе есть экземпляры. По умолчанию (`AppSettings.CheckCategories == null`, то есть выбор ещё не делали) отмечены **рекомендуемые** — модельные категории с `Category.HasMaterialQuantities`, кроме служебных (`OST_RvtLinks`, `OST_Grids`, `OST_Levels`, `OST_ImportObjectStyles`). Сохранённый список применяется к категориям текущего документа, отсутствующие в документе пропускаются.
  Сводка рядом с кнопкой (`CategoriesSummary`): «Категории не выбраны» при пустом выборе, «Проверяются рекомендуемые категории (N)» при наборе, совпадающем с рекомендуемым для документа, иначе «Выбрано категорий: N из M». Пустой выбор блокирует прогон сообщением «Категории не выбраны — отметьте хотя бы одну категорию.»
- **Шаг 2 «Допуск и правило сравнения»**: поле **«Допуск, мм»** (число, дефолт **20**, диапазон **1…1000**, значение вне диапазона приводится к ближайшей границе) — максимальное отклонение геометрии, при котором элементы считаются дублями. Допуск применяется к каждой оси к двум величинам: разнице габаритов и смещению центров габаритных ящиков. Для правила «по оси» тот же допуск — максимальное расстояние между осями: оси должны почти пересечься (или пройти друг от друга не дальше допуска). Чекбокс **«Только в одном хост-элементе»** (`SameHostWallOnly`, дефолт включён): пара проверяется, только если у обоих элементов один и тот же хост (`FamilyInstance.Host`: у двери — стена, у балки — уровень). Если хост хотя бы у одного элемента не читается (элемент не `FamilyInstance`/хоста нет), пара не отбрасывается — сравнивается геометрия. Правило действует и на пары «по оси».
- **Шаг 3 «Код классификатора и вложенные элементы»**: поле **«Параметр кода»** (текст, дефолт **«Код по классификатору»**): имя параметра классификатора, по которому собираются ведомости; значение читается **с типа, затем с экземпляра**; пустое значение поля заменяется дефолтом. Поле **«Коды-исключения»** (текст, дефолт **«999»**): коды через запятую/точку с запятой/пробел, по которым вложенные пары **не** считаются дублями; `999` — проектная заглушка «не классифицировано», такие элементы в ведомостях не участвуют; исключения действуют только на правило кода, геометрические дубли находятся независимо от кода. Чекбокс **«Проверять вложенные элементы по коду»** (дефолт включён): родительский элемент и его общий вложенный элемент (shared nested, `FamilyInstance.SuperComponent`) с тем же непустым кодом — дубль; родитель «Основной», вложенный элемент «Дубль». Категории родителя и вложенного элемента могут различаться, но оба элемента должны попасть в проверяемые категории (обе категории отмечены на шаге 1). Чекбокс **«Основным считать элемент с заполненным кодом»** (`PreferFilledCodeAsPrimary`, дефолт **включён**): среди читаемых Id предпочитает элементом «Основной» участника с непустым кодом классификатора; при одинаковой заполненности кода (у всех или ни у кого) основной — наименьший читаемый Id, для вложенных групп — родитель. На R22/R23 отрицательные Id не обгоняют читаемые; при выключенной галочке основной всегда наименьший читаемый Id.
- Кнопка **«Проверить»**; во время прогона `IsBusy`, повторный запуск заблокирован. Гварды запуска: нет документа — «Откройте документ, чтобы выполнить проверку.»; каталог ещё не загружен — «Список категорий ещё загружается — повторите через секунду.»; пустой выбор категорий — сообщение из шага 1.
- Строка состояния (`StatusMessageBar`): при `ElementCount == 0` — «Элементов в выбранных категориях нет — проверять нечего.», иначе `Summary/DuplicateSummaryText.Format`: «Проверено элементов: N · пропущено без геометрии: K · групп дублей: G (из них вложенных: T) · лишних элементов: L».
- После успешного прогона окно автоматически переключается на вкладку «Результаты».
- Сканируется **весь документ** (не активный вид); связанные модели не сканируются.

### Вкладка «Результаты»

Таблица — одна строка на элемент, входящий в группу дублей. Первая колонка — служебная (без фильтра): флажок строки `ResultRowViewModel.IsSelected`; в заголовке — мастер-чекбокс `ResultsTabViewModel.IsAllSelected` (`bool?`, `IsThreeState=True`, синхронизация через `SelectAllTracker<ResultRowViewModel>` по **видимым** строкам `Rows`: при смене фильтра `TableFilterController.Changed` перестраивает трекер, поэтому мастер-чекбокс отмечает/снимает только видимые строки и его состояние считается по ним). Колонки (все с фильтрами `tables:TableFiltering.FilterPath`, кроме служебных):

| Колонка | Содержимое |
|---|---|
| Флажок | отметка строки для команд «Выделить в модели», «Удалить выделенные» и «Копировать Id»; мастер-чекбокс в заголовке отмечает/снимает все строки |
| Группа | номер группы (1..G), по возрастанию, внутри группы «основной» элемент первым |
| Id | `ElementId` (как long) |
| Статус | «Основной» / «Дубль» (цвет: «Основной» — зелёный, «Дубль» — красный акцент ошибки) |
| Категория | `CategoryName` элемента; фильтр — `tables:TableFiltering.ValuesOnly="True"` (выбор значения из списка) |
| Тип дубля | «Геометрия», «По оси» или «Вложенный элемент» — по какому правилу сработала группа |
| Код | значение параметра кода (тип, затем экземпляр), по которому совпала пара; пусто, если не заполнен |
| Марка | параметр «Марка» (`ALL_MODEL_MARK`), экземпляр затем тип; пусто, если нет |
| Семейство | имя семейства; пусто у элемента не из семейства (стена, перекрытие и т. п.) |
| Тип | имя типоразмера/типа элемента |
| Уровень | имя уровня |
| Хост-элемент | имя хост-элемента (стена-основа двери, уровень балки); пусто, если хоста нет |
| Отклонение центра, мм | смещение центра габарита относительно «основного» элемента группы |
| Отклонение размеров, мм | максимальная разница габаритов по осям относительно «основного» |
| Пересечение, % | объём пересечения габаритов / объём меньшего габарита, % |

Кнопки работают только с **видимыми** (прошедшими фильтры) строками: **«Выделить в модели»** (только отмеченные флажками видимые строки; без отметок — сообщение и ничего не выделяется), **«Удалить выделенные»** (только отмеченные флажками видимые строки), **«Копировать Id»** (отмеченные видимые, иначе все видимые). Отметки скрытых фильтром строк сохраняются, но в действия не входят, пока строка снова не станет видимой. Двойной клик по строке — выделить этот элемент в модели. Счётчик «Показано X из Y» (`tables:TableFiltering.CounterTarget`), оверлей пустой таблицы (`TableEmptyOverlay`): «Запустите проверку, чтобы увидеть результаты», «Элементов в выбранных категориях нет», «Дублей не найдено — все элементы уникальны по геометрии», «Ничего не найдено по заданным фильтрам». Строка состояния — сводка прогона; `IsBusy` на время выделения и удаления. Сортировка колонок включена, заголовки — строки.

Фильтры колонок (`tables:TableFiltering.FilterPath` → `TableFilterController` + `ColumnFilter`) — общий для всех таблиц шаблон `BimContour.Revit.Ui`: попап колонки — список условий «Равно», «Не равно», «Содержит», «Не содержит», «Пустое», «Не пустое»; несколько условий на колонку, логика «Все условия (И)»/«Любое условие (ИЛИ)»; незаполненное значение условия игнорируется. Колонки с >5 уникальными значениями (и не `tables:TableFiltering.ValuesOnly`) показывают текстовые поля значения, остальные — редактируемый список каскадных значений (строки, прошедшие фильтры других колонок, плюс значения собственных условий). Пустые ячейки фильтруются условием «Пустое». Матчер вынесен в `BimContour.Revit.Ui.Core.Tables.ColumnFilterMatcher` и покрыт тестами.

**Удаление:**

- Кнопка работает только с отмеченными флажками **видимыми** строками; без отметок даёт сообщение «Отметьте строки в таблице для удаления.». Подтверждение — модальный диалог с количеством удаляемых элементов (только видимые отмеченные) и напоминанием про Ctrl+Z. После перестроения таблицы (новый прогон, удаление) отметки сбрасываются.
- План удаления строит Core `Deletion/DuplicateDeletionPlanner.Plan(report, selectedIds)`: если выбраны **все** строки группы, основной элемент остаётся, а удаляются остальные выбранные (для пары — ровно один элемент); если выбрана часть строк — удаляются именно выбранные. Неположительные Id (R22/R23) и Id вне текущего отчёта пропускаются со счётчиками. План никогда не удаляет группу целиком.
- Revit-слой `Services/ElementDeletionService.Delete(uiApplication, ids, sourceDocumentKey)` — guard по `DocumentIdentity.Key`, проверка `Document.IsReadOnly`, одна транзакция «Поиск дублей: удаление дублей»; предупреждения транзакции снимаются `DeletionWarningPreprocessor` (иначе диалог предупреждения блокирует внешнее событие), ошибки откатывают транзакцию. Возвращает `DeletionResult` (успех, сообщение, фактически удалённые Id включая зависимые, число пропущенных Id).
- После успеха `ResultsTabViewModel` строит обновлённый отчёт через Core `Deletion/DuplicateDeletionPlanner.RemoveDeleted`: удалённые участники убираются из групп, группы с оставшимся одним элементом исчезают (дубля больше нет), выжившие группы перенумеровываются с 1, при удалённом основном элементе основной назначается первый выживший. Таблица и сводка в «Результатах» обновляются, строка состояния «Проверки» тоже, выделение сбрасывается.

«Основной» элемент группы: для вложенной группы — **родитель** (вложенный элемент не может существовать без него). Для остальных при включённом `PreferFilledCodeAsPrimary` (дефолт) — элемент с **заполненным кодом классификатора** среди читаемых Id; если код заполнен у всех или ни у кого — элемент с **наименьшим читаемым Id** (создан первой). На Revit 2022/2023 Id, которые API отдаёт отрицательными из-за int32-ограничения, сортируются последними и основными не становятся, пока есть читаемый Id, чтобы «основной» элемент всегда был выделяемым; если все Id отрицательные, предпочтение по коду действует и среди них. Остальные — «Дубль».
Группа — компонента связности графа «пара совпадает по геометрии» и «вложенный элемент с кодом родителя» (цепочка A≈B, B≈C даёт одну группу из трёх, даже если A и C различаются больше допуска).
Отклонения в строках считаются относительно «основного» элемента; для вложенных пар они могут быть большими — это нормально (габариты родителя и вложенного элемента различаются).

### Смена документа

Окно немодальное: при смене активного документа (повторное открытие окна или `Activated`) таблица результатов очищается, если документ-источник другой, и список категорий перечитывается (`MainViewModel.ResetForDocumentChange` → `CheckTabViewModel.ReloadCategories`). Сохранённые имена категорий применяются к каталогу нового документа, отсутствующие в нём пропускаются. «Выделить в модели» проверяет `DocumentIdentity.Key` и не выделяет элементы другого документа (сообщение об этом).

## Контракты Core

`BimContour.Revit.DuplicateFinder.Core`, `netstandard2.0`, без ссылок на Revit. Единицы Core — **футы** (внутренние единицы Revit); наружу (UI) значения отдаются в мм и % через `UnitConverter`.

### `Geometry/Point3`, `Geometry/Bounds3`

Как в `LinkedElementFinder.Core` (можно скопировать — модули не ссылаются на чужие Core): `Point3` (X, Y, Z, `Equals`), `Bounds3`: `Empty`, `IsEmpty`, `IsValid`, `Min`/`Max` (ctor нормализует порядок), `Center`, `Size`, `Volume`, `Union`, `Padded(double)`, `OverlapVolume(Bounds3)`. `OverlapRatio` считает детектор.

### `Geometry/Axis3`

Ось линейного элемента — отрезок в тех же единицах: `Axis3(Point3 start, Point3 end)`, `Start`, `End`, `Length`, `IsEmpty` (нет оси/нулевая длина), `Direction` (единичный вектор; ноль у пустой оси). Строится только по прямой привязанной `LocationCurve.Curve as Line`; у изогнутых элементов, стен и перекрытий оси нет.

### `Units/UnitConverter`

- `const double FeetPerMillimeter = 1.0 / 304.8`
- `double MillimetersToFeet(double mm)`
- `double FeetToMillimeters(double feet)`

### `Detection/ElementSnapshot`

```csharp
public sealed class ElementSnapshot
{
    public ElementSnapshot(long elementId, string uniqueId, long categoryId, string categoryName,
        string levelName, string familyName, string typeName, string mark, long hostId, string hostName,
        Bounds3 bounds, long superComponentId = 0, string? classificationCode = null, Axis3 axis = default);
    public long ElementId { get; }
    public string UniqueId { get; }
    public long CategoryId { get; }           // <= 0 — категория не прочитана
    public string CategoryName { get; }       // пусто, если категория не прочитана
    public string LevelName { get; }
    public string FamilyName { get; }         // пусто у элемента не из семейства
    public string TypeName { get; }
    public string Mark { get; }
    public long HostId { get; }               // <= 0 — хост неизвестен
    public string HostName { get; }
    public Bounds3 Bounds { get; }            // футы, координаты модели
    public bool HasGeometry { get; }          // !Bounds.IsEmpty
    public long SuperComponentId { get; }     // <= 0 — не вложенный элемент
    public string ClassificationCode { get; } // код (trimmed), пусто — не заполнен
    public Axis3 Axis { get; }                // пустая ось — правило «по оси» не применяется
    public bool HasAxis { get; }              // !Axis.IsEmpty
}
```

`CategoryId` — ключ геометрического правила и правила «по оси»: пара сравнивается, только когда идентификаторы категорий равны. `ClassificationCode` — параметр с типа, затем с экземпляра. `Axis` — прямолинейная ось линейного экземпляра; у нелинейных и системных элементов пустая.

### `Detection/BoxComparer`

```csharp
public sealed class BoxMatch
{
    public bool IsMatch { get; }
    public double CenterDeviation { get; }  // футы, max по осям (центры без перестановки)
    public double SizeDeviation { get; }    // футы, max по осям (лучшая перестановка)
    public double OverlapRatio { get; }     // 0..1 объём пересечения / объём меньшего ящика
}

public static class BoxComparer
{
    public static BoxMatch Compare(Bounds3 a, Bounds3 b, double tolerance);
}
```

Семантика: **центры** сравниваются без перестановки (дубль стоит на том же месте), а для **габаритов** перебираются две перестановки горизонтальных осей (тождественная и `x↔y` — элемент, повёрнутый на 90° вокруг вертикальной оси: ширина и глубина меняются местами в габаритном ящике). Берётся перестановка с меньшим `max(CenterDeviation, SizeDeviation)`, при равенстве — тождественная (результат детерминирован). Пара — дубль (`IsMatch`), если для выбранной перестановки **по каждой оси** `|Δcenter| <= tolerance` и `|Δsize| <= tolerance`. `tolerance` — футы, отрицательный приводится к 0. Ящики с пустым `Bounds3.Empty` не сравниваются (`IsMatch = false`). `OverlapRatio` считается по исходным (не переставленным) ящикам; пустой объём меньшего ящика даёт 0.

### `Detection/AxisComparer`

```csharp
public sealed class AxisMatch
{
    public bool IsMatch { get; }
    public double AngleDegrees { get; }   // угол между направлениями осей
    public double Distance { get; }       // наименьшее расстояние между отрезками, футы
    public double OverlapRatio { get; }   // 0..1 перекрытие осей / длина короткой оси
    public static AxisMatch None { get; }
}

public static class AxisComparer
{
    public const double MaximumAngleDegrees = 2.0;
    public const double MinimumOverlapRatio = 0.8;

    public static AxisMatch Compare(Axis3 first, Axis3 second, double tolerance);
}
```

Семантика: пара осей — дубль (`IsMatch`), если одновременно **угол между направлениями ≤ 2°** (обратное направление — тот же угол), **наименьшее расстояние между отрезками ≤ допуска** (отрезки почти пересекаются; расстояние считается по ближайшим точкам самих отрезков, а не их бесконечных прямых) и **перекрытие осей ≥ 80 % длины короткой** (проекции обеих осей на направление длинной; концы «стык в стык» дают 0 и не матчатся). Пустая ось не матчится (`None`). Так ловится наклонная копия балки: оси почти совпадают, а габариты расходятся больше допуска.

### `Detection/DuplicateDetector`

```csharp
public enum DuplicateKind { Geometry, Axis, Nested }

public sealed class DuplicateDetectionOptions
{
    public double Tolerance { get; set; } = 20 * UnitConverter.FeetPerMillimeter;
    public bool SameHostWallOnly { get; set; } = true;
    public bool DetectNestedByCode { get; set; } = true;
    public bool PreferFilledCodeAsPrimary { get; set; } = true;
    public IReadOnlyCollection<string> ExcludedCodes { get; set; } = Array.Empty<string>();
}

public static class CodeListParser
{
    // Разделители: , ; | пробел/таб/перевод строки; trim, дедуп без учёта регистра, порядок сохраняется.
    public static IReadOnlyList<string> Parse(string? text);
}

public sealed class DuplicateMember
{
    public ElementSnapshot Element { get; }
    public bool IsPrimary { get; }
    public double CenterDeviationMm { get; }
    public double SizeDeviationMm { get; }
    public double OverlapPercent { get; }
}

public sealed class DuplicateCluster
{
    public int Number { get; }                       // 1..N
    public ElementSnapshot Primary { get; }          // родитель для Nested, иначе минимальный читаемый Id
    public IReadOnlyList<DuplicateMember> Members { get; } // Primary первым, далее по читаемому Id
    public DuplicateKind Kind { get; }
    public bool IsNested { get; }
    public bool IsAxis { get; }
}

public sealed class DuplicateReport
{
    public DuplicateReport(IReadOnlyList<DuplicateCluster> clusters, int elementCount, int elementsWithoutGeometry);
    public static DuplicateReport Empty { get; }
    public IReadOnlyList<DuplicateCluster> Clusters { get; }
    public int ElementCount { get; }
    public int ElementsWithoutGeometry { get; }
    public int ClusterCount { get; }
    public int NestedClusterCount { get; } // сколько групп найдено по коду (Kind == Nested)
    public int DuplicateCount { get; }     // Members - Clusters
}

public sealed class DuplicateDetector
{
    public DuplicateReport Detect(IReadOnlyList<ElementSnapshot> elements, DuplicateDetectionOptions? options = null);
}
```

Алгоритм: элементы без геометрии отбрасываются и считаются (`ElementsWithoutGeometry`); **широкий проход** — пространственная сетка по центру ящика с шагом `max(tolerance, 0.01 ft)`, проверяются 27 соседних ячеек (необходимое условие дубля — `max(|Δcx|,|Δcy|,|Δcz|) <= tolerance`, перестановка осей модуль координат не меняет); для кандидатов — `BoxComparer.Compare` + фильтр «одна категория» (пара отбрасывается, если `CategoryId` различаются) + фильтр «один хост» (`SameHostWallOnly`: пара отбрасывается, только если **оба** хоста известны и различаются). Затем **проход по осям**: элементы с осью (прямолинейная привязанная `LocationCurve`) группируются по категории и заметаются по минимальному X осей (активными остаются элементы, чей X-диапазон дотягивается до текущего), фильтруются по Y/Z-диапазонам (необходимое условие расстояния ≤ допуска) и по тому же фильтру хоста, после чего `AxisComparer.Compare`. Пара, уже связанная по габаритам, в проходе по осям пропускается — её группа остаётся «Геометрией». Затем **вложенный проход** (если `DetectNestedByCode`): для каждого элемента с `SuperComponentId > 0` находится родитель среди элементов с геометрией; если код ребёнка не входит в `ExcludedCodes` (trim, OrdinalIgnoreCase), у обоих код непустой и равен (OrdinalIgnoreCase, после trim) — пара объединяется, ребёнок помечается как nested; категории родителя и ребёнка не сравниваются. Все пары объединяются union-find; группа `Nested`, если содержит хотя бы одного вложенного ребёнка, иначе `Axis`, если в ней есть пара, найденная по оси, иначе `Geometry`. Группы размера >= 2 сортируются по Id «основного» элемента; внутри группы для Nested «основной» — родитель (первый не-ребёнок по читаемому Id), для остальных при `PreferFilledCodeAsPrimary` — первый по читаемому Id среди участников с непустым `ClassificationCode` (если таких нет — первый по читаемому Id; если читаемых нет вовсе, предпочтение по коду действует среди отрицательных), а при выключенной галочке — первый по читаемому Id (сначала неотрицательные по возрастанию, затем отрицательные R22/R23-Id — тоже по возрастанию: так «основной» элемент остаётся читаемым и выделяемым); далее участники по читаемому Id. Сложность близка к O(N) для реалистичных моделей (порядок элементов не важен, результат детерминирован).

### `Summary/DuplicateSummaryText`

```csharp
public static class DuplicateSummaryText
{
    public static string Format(DuplicateReport report);
}
```

Точный формат (разделитель — `" · "`, части по порядку): `"Проверено элементов: {ElementCount}"`, при `ElementsWithoutGeometry > 0` — `"пропущено без геометрии: {K}"`, далее при `ClusterCount > 0`: `"групп дублей: {G} (из них вложенных: {T})"` при `T > 0` (иначе `"групп дублей: {G}"`) и `"лишних элементов: {L}"`, иначе — `"дублей не найдено"`. Примеры: `"Проверено элементов: 620 · пропущено без геометрии: 3 · групп дублей: 2 (из них вложенных: 1) · лишних элементов: 3"`, `"Проверено элементов: 620 · групп дублей: 2 · лишних элементов: 3"`, `"Проверено элементов: 620 · дублей не найдено"`.

### `Deletion/DuplicateDeletionPlanner`

```csharp
public sealed class DuplicateDeletionPlan
{
    public IReadOnlyList<long> DeleteIds { get; }
    public int DeleteCount { get; }
    public int SkippedPrimaryCount { get; }
    public int SkippedUnreadableCount { get; }
    public int SkippedUnknownCount { get; }
    public bool HasActions { get; }
}

public static class DuplicateDeletionPlanner
{
    public static DuplicateDeletionPlan Plan(DuplicateReport report, IEnumerable<long> selectedIds);
    public static DuplicateReport RemoveDeleted(DuplicateReport report, IEnumerable<long> deletedIds);
}
```

`Plan`: выбранные Id дедуплицируются; id вне отчёта считаются `SkippedUnknownCount`. Для каждой группы: если выбраны все её участники, основной член пропускается (`SkippedPrimaryCount`), остальные идут в удаление; если выбрана часть — в удаление идут все выбранные участники. Неположительные Id нечитаемых R22/R23-элементов пропускаются (`SkippedUnreadableCount`). Группа никогда не удаляется целиком.

`RemoveDeleted`: удалённые участники убираются из групп; группа с <2 оставшимися участниками исчезает; выжившие группы перенумеровываются с 1; если основной участник был удалён, основной назначается первый выживший (его отклонения обнуляются, `IsPrimary` переставляется); если удаление не затронуло ни одного участника, возвращается исходный отчёт.

## Контракты Revit-слоя

- `Services/ElementSnapshotBuilder` — `ElementSnapshot Build(Document document, Element element, string codeParameterName)`: читает любой элемент, не только `FamilyInstance`. `ElementId` (`element.Id.ToLong()`, try/catch → 0), `UniqueId`; `CategoryId = element.Category?.Id.ToLong() ?? 0`, `CategoryName = element.Category?.Name ?? ""`; имя уровня по `Element.LevelId`; семейство/тип — `FamilyInstance.Symbol` (`Symbol.Family.Name`, `Symbol.Name`), а у элемента без символа имя типа через `element.GetTypeId()` (положительный id) → `document.GetElement(typeId)?.Name`; «Марка» — параметр `ALL_MODEL_MARK` **с экземпляра, затем с типового элемента**; хост — `FamilyInstance.Host` (нет хоста — `hostId <= 0`), имя хоста — `host.Name`; `Bounds` — `element.get_BoundingBox(null)`, фолбэк — вершины солидов/`GeometryInstance` (`DetailLevel.Fine`); `SuperComponentId` — `FamilyInstance.SuperComponent`; `Axis` — у `FamilyInstance` `Location as LocationCurve` → `Curve as Line` → `IsBound`, концы `GetEndPoint(0/1)`; иначе пустая ось; `ClassificationCode` — параметр `codeParameterName` **с типа, затем с экземпляра**, trimmed. Все чтения best-effort, исключения логируются («DuplicateFinder: не удалось прочитать …»), метод не бросает.
- `Services/CategoryCatalog` — каталог категорий документа без состояния. `IReadOnlyList<CategoryOption> ListCategories(Document document)`: модельные категории, у которых в документе есть экземпляры, минус служебные (`OST_RvtLinks`, `OST_Grids`, `OST_Levels`, `OST_ImportObjectStyles`); `IsRecommended = Category.HasMaterialQuantities` (try/catch → false); сортировка по `DisplayName` (OrdinalIgnoreCase). Присутствие категории определяется одним проходом коллектора (`ElementMulticategoryFilter` по модельным id, `.Instances()`), а не `GetElementCount` по каждой категории. `IReadOnlyList<string> RecommendedCategoryNames(Document document)` — `ListCategories` → `IsRecommended` → `BuiltInName`. `IReadOnlyList<ElementId> ResolveCategoryIds(Document document, IReadOnlyList<string> names)` — `Enum.TryParse<BuiltInCategory>` (без учёта регистра) → `ToCategory(document)`, невалидные/фантомные пропускаются, id дедуплицируются с сохранением порядка. `Services/CategoryOption` — `BuiltInName`, `DisplayName`, `IsRecommended`.
- `Services/DuplicateScanner` — `DuplicateScanResult Scan(Document document, double toleranceMm, bool sameHostWallOnly, IReadOnlyList<string> categoryNames, string codeParameterName, bool detectNestedByCode, string excludedCodes, bool preferFilledCodeAsPrimary)`; `DuplicateScanResult` (в модуле): `DuplicateReport Report`, `string DocumentKey`. Категории резолвятся `CategoryCatalog.ResolveCategoryIds`; пустой набор id даёт пустой отчёт (`new DuplicateReport(Array.Empty<DuplicateCluster>(), 0, 0)`). Отбор — `document.CollectElements().WherePasses(new ElementMulticategoryFilter(ids)).Instances().ToElements()` (без фильтра по `FamilyInstance`: стены и перекрытия тоже проверяются), на каждый элемент — снапшот; сбой чтения даёт снапшот с пустыми полями и `Bounds3.Empty` (учитывается как «без геометрии»). `DuplicateDetectionOptions` заполняются допуском в футах (`UnitConverter.MillimetersToFeet`), флагами (`SameHostWallOnly`, `DetectNestedByCode`, `PreferFilledCodeAsPrimary`) и `CodeListParser.Parse(excludedCodes)`. Метод вызывается на Revit-потоке; `DocumentKey` считается там же.
- `Services/ElementSelectionService` — `SelectionResult Select(UIApplication, IReadOnlyList<long> ids, string? sourceDocumentKey)`: guard по документу (сообщение «Дубли найдены в другом документе — переключитесь на него или выполните проверку заново.»), только `id > 0`, лимит 10 000, `SetElementIds` + `ShowElements`, best-effort с сообщением об ошибке; отрицательные R22/R23-Id пропускаются, в сообщении — сколько Id пропущено; если ни один неотрицательный Id не читается — отдельное сообщение (ограничение версии, а не ошибка модели). Тексты сообщений — про «элементы».
- `Services/ElementDeletionService` — `DeletionResult Delete(UIApplication, IReadOnlyList<long> ids, string? sourceDocumentKey)`: guard по документу, `Document.IsReadOnly` — отдельное сообщение, неположительные/нечитаемые и отсутствующие в документе Id пропускаются со счётчиком, одна транзакция «Поиск дублей: удаление дублей» с `DeletionWarningPreprocessor` (снимает предупреждения и пишет их в лог, ошибки откатывают транзакцию), `Document.Delete` одним вызовом; `DeletionResult` несёт успех, сообщение «Удалено элементов: N.» (+ «Пропущено Id: K.»), фактические удалённые Id (включая зависимые) и число пропущенных. `RevitElementIds.TryCreate` — общий для выбора и удаления перевод long→`ElementId` с отсечением >int.MaxValue на R22/R23.
- `ViewModels/ResultsTabViewModel` — выбор строк флажками (`ResultRowViewModel.IsSelected`, `SelectAllTracker` по видимым строкам `Rows`, `IsAllSelected`) и `DeleteSelectedCommand`: guard отсутствия отмеченных видимых строк и отсутствия действий плана, подтверждение через `MessageBox` (владелец — активное окно), вызов удаления на Revit-потоке через `RevitTaskExecutor`, обновление отчёта/таблицы/сводки на UI-потоке, событие `ReportUpdated` обновляет строку состояния `CheckTabViewModel.ApplyUpdatedReport`.
- UI категорий: `ViewModels/CategoryCheckItem` (`BuiltInName`, `DisplayName`, `IsRecommended`, `IsSelected`) и `Views/CategoriesDialog.Pick(Window? owner, string title, IReadOnlyList<CategoryCheckItem> all, IReadOnlyList<string> selected)` → отмеченные `BuiltInName`; на отмене — исходный `selected`.
- Все обращения к Revit API из окна — `RevitTaskExecutor.Post`; обновление UI — `Dispatcher` (`InvokeIfNeeded`). Это касается и `MainView.Activated`: проверка смены документа идёт на Revit-потоке (обёртку `UIApplication` из контекста команды нельзя разыменовывать в WPF-событии).

## Файлы и владение

| Область | Файлы |
|---|---|
| Lead (`lead`) | `docs/specs/DuplicateFinder.md`, `docs/modules.md`, `BimContour.Revit.slnx`, `template/src/BimContour.Revit.Host/BimContour.Revit.Host.csproj`, `Makefile`, `AGENTS.md`, `README.md`, `AppSettings.cs`/`Host.cs`/`Constants.cs`/`DuplicateFinderPlugin.cs` модуля |
| Core | `src/BimContour.Revit.DuplicateFinder.Core/**` (`Detection/ElementSnapshot`, `Detection/DuplicateDetector`, `Detection/BoxComparer`, `Deletion/DuplicateDeletionPlanner`, `Geometry/Bounds3`, `Units/UnitConverter`, `Summary/DuplicateSummaryText`) |
| Revit-слой | `src/BimContour.Revit.DuplicateFinder/**` (csproj, Services, ViewModels, Views, Managers, Commands, `icons.json`, `Resources/Icons/**` через `make icons`) |
| Справка | `src/BimContour.Revit.DuplicateFinder/docs-for-user/**` |
| Тесты | `tests/BimContour.Revit.DuplicateFinder.Core.Tests/**` |

Модуль **не ссылается** на чужие `*.Core` (seal): только свой `BimContour.Revit.DuplicateFinder.Core`.

## Имена и подключение

- `IBimContourPlugin.Name` — `"BimContour.Revit.DuplicateFinder"`; `DisplayName` — «Поиск дублей» / `Duplicate Finder`; текст кнопки — «Поиск\nдублей» / «Find\nduplicates»; `LocalizedText` + `IsRussian()`.
- Панель ленты — `BimContourGroups.Model`, идемпотентно (`BimContourPanel.GetOrCreatePanel` + `HasPushButton<StartupCommand>`), иконки `RibbonIcons.For<StartupCommand>()`.
- Настройки — `JsonSettingsStore<AppSettings>("DuplicateFinder")` (+ `LoggingDefaults` с именем `"DuplicateFinder"`, `InstructionManager(() => DuplicateFinderPlugin.DisplayName, docsRoot)`), данные в `C:\Users\Public\Documents\BimContour\DuplicateFinder\`. `AppSettings : UiSettings` хранит `ToleranceMm`, `SameHostWallOnly`, `CodeParameterName`, `DetectNestedByCode`, `PreferFilledCodeAsPrimary`, `ExcludedCodes` и `CheckCategories`: имена `BuiltInCategory` выбранных категорий; `null` — выбор ещё не делали (окно отмечает рекомендуемые), пустой список — «ничего не выбрано».
- Справка: `docs-for-user/` модуля копируется host'ом в `docs-for-user/DuplicateFinder/`.

## Правила (из AGENTS.md, критично)

- Revit API — только на Revit-потоке; UI-коллекции — через `Dispatcher`; `BulkObservableCollection` для массовой замены строк.
- Id — `long`; `ToElement`/`GetElement` только для `id > 0` (R22/R23: отрицательные id из int32).
- Документы сравнивать только по `DocumentIdentity.Key`.
- Nice3point Toolkit/Extensions вместо сырого API, где есть эквивалент (загружать skills `revit-element-collector`, `revit-element-and-parameter-access`, `revit-external-events`, `revit-utils-extensions`, `csharp-style`).
- В модель пишет только команда удаления выделенных дублей (одна транзакция, подтверждение, откат при ошибке, группа никогда не удаляется целиком); проверка, фильтры и выделение модель не меняют.
- Таблицы — `FilterableTableStyle` + `TableFiltering.FilterPath`, заголовки строками, звёздная колонка одна.

## Приёмка

1. `make build` (R22 и R24) — зелёный; `make test` — зелёный, включая новые Core-тесты (правило «одна категория», вложенная пара разных категорий, поля `CategoryId`/`CategoryName`, новый формат сводки, `AxisComparer` и правило «по оси»: наклонная копия, параллельные оси врозь, стык в стык, поворот на 90°, влияние допуска и хоста; `PrimaryPreferenceTests`: выбор основного по заполненному коду, выключение правила, оба/ни одного кода заполнены, R22/R23-отрицательные Id, вложенный родитель; `DuplicateDeletionPlanner`: полный/частичный выбор пары и группы из трёх, нечитаемые/неизвестные Id, `RemoveDeleted`; `ColumnFilterMatcher`: Равно/Не равно/Содержит/Не содержит/Пустое/Не пустое, И/ИЛИ, неполные условия).
2. `make icons` — иконки модуля на месте.
3. Ручной smoke (Revit), документ с дублями разных категорий:
   - вкладка «Проверка»: по умолчанию отмечены рекомендуемые категории с материальными объёмами, кроме служебных; выбор сохраняется между открытиями окна; при пустом выборе прогон блокируется сообщением;
   - дубли балок «контур в контур» → одна группа, 2 строки («Основной» + «Дубль»), в колонке «Категория» — «Каркас несущий»; сдвиг на 5 мм при допуске 20 мм → всё ещё дубль; сдвиг 500 мм → не дубль; поворот на 90° → дубль;
   - наклонная копия балки (та же ось, другой конец по высоте) при допуске 50 мм → группа «По оси», даже когда габариты расходятся на сотни мм; параллельные балки той же категории, разнесённые на несколько метров → не дубли; две балки на одной оси стык в стык → не дубли; балки, пересекающиеся под углом (крест) → не дубли; две совпадающие балки при включённом правиле хоста и разных известных хостах → не дубли;
   - элементы разных категорий с совпадающими габаритами → не дубли;
   - правило хоста: две одинаковые балки на разных уровнях при включённом правиле → не дубли, при выключенном → дубли; двери с нечитаемой стеной-основой сравниваются по геометрии;
   - вложенная пара: родитель и shared nested элемент с тем же кодом (категории могут различаться) → группа «Вложенный элемент», родитель «Основной»; если категория родителя или вложенного элемента не отмечена → пары нет; с разными кодами → не дубль; код из «Кодов-исключений» (по умолчанию `999`) → не дубль; одинаковый код `999` у геометрически совпадающих элементов → геометрический дубль остаётся;
   - «Выделить в модели» выделяет элементы; при переходе на другой документ таблица очищается, список категорий перечитывается.
   - «Удалить выделенные»: на паре с выбранными обеими строками удаляется только «Дубль», «Основной» остаётся; на частичном выборе удаляются выбранные строки; после удаления строки и разрешённые группы уходят из таблицы, сводка в «Результатах» и строка состояния «Проверки» обновляются; отмена в Revit (Ctrl+Z) возвращает элементы.
   - «Основным считать элемент с заполненным кодом»: у пары с кодом только у одного элемента «Основной» — элемент с кодом (при включённой галочке) и элемент с наименьшим читаемым Id (при выключенной); если код у обоих или ни у кого — наименьший читаемый Id; для вложенной пары основной всегда родитель.
   - фильтр колонки: «Не равно», «Пустое», несколько условий с И и ИЛИ, значения из каскадного списка, счётчик «Показано X из Y» и подсветка воронки.
   Smoke не автоматизируется — отметить в коммите.
4. Справка `docs-for-user` и раздел в `docs/modules.md`.

