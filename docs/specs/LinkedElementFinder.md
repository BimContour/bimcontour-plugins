# LinkedElementFinder — спецификация

Модуль `BimContour.Revit.LinkedElementFinder` (+ `.Core`): поиск элемента по Id в связанной модели
с переходом в 3D. Реализация — по шаблону текущего стека: вкладки, своя справка, настройки, таблицы
с фильтрами, Core-слой с тестами, лента, документация.

## Зачем

Инженер согласовывает модели: элемент живёт в **связанной** модели (АР/КР/ИОС), и от него есть
только Id (из письма, отчёта, скриншота, спецификации). Нужно за секунды увидеть этот элемент в
своей модели: 3D-вид, приближенный к элементу, в рамке секционного бокса, не заслонённый другими
связями. Обратная задача — указать элемент в связи и получить его Id.

## UX

Окно `MainView` (`PluginWindow`, 3 вкладки, кнопка «Инструкция» из `PluginMainViewModelBase`).

### Вкладка «Поиск»

- Таблица **источников**: текущий документ (опционально) + каждая связь. Колонки: чекбокс,
  Имя, Тип (связь/текущий документ), Состояние (Загружена / Не загружена), Действие.
  Кнопки: «Выбрать всё», «Отключить всё», «Инвертировать», «Загрузить связь» (для выбранной
  незагруженной; `RevitLinkType.Load` с подавлением ошибок).
- Поле **Id** (многострочное): разделители `;` `,` пробел/таб/перевод строки, поддержка диапазонов
  `100-120`, префикс `#`, дедуп, порядок сохраняется, лимит 1000 (дальше — предупреждение
  «взяты первые 1000»). Кнопки: «Вставить из буфера», «Очистить».
- Кнопка **«Указать в модели»**: окно скрывается, `PickObject(ObjectType.LinkedElement)`, окно
  возвращается: заполняет Id, отмечает источник, показывает имя/категорию элемента.
- Основные кнопки: **«Найти и показать в 3D»** (поиск + переход) и **«Найти»** (только таблица).
- Строка состояния (`StatusMessageBar`): сводка «Найдено X, не найдено Y, ошибок Z, незагруженных
  связей N», ошибки — `IsError`.

### Вкладка «Результаты»

Таблица найденного (SourceName, Id, Статус, Имя элемента, Категория, Уровень, UniqueId, Сообщение):
фильтры колонок (`TableFiltering`), счётчик «Показано X из Y», зебра/ресайз. Кнопки: «Показать
выделенные в 3D», «Показать все», «Копировать Id», «Выделить в модели» (только для найденных в
текущем документе; для связей — переход в 3D). Двойной клик по строке — показать в 3D.

### Вкладка «Настройки»

`AppSettings` (см. ниже): имя 3D-вида, отдельный вид на каждый элемент, отступ секционного бокса
(мм), минимальный размер бокса (мм), скрывать другие связи, изолировать категорию найденного,
открывать вид после поиска, искать в текущем документе по умолчанию. Дистанция камеры — не
настройка: для ортогонального 3D-вида она не влияет на масштаб, поэтому плагин ставит глаз по
диагонали бокса (1.25) и кадрирует `ZoomAndCenterRectangle`.

## Возможности

1. Мультивыбор связей и мультисписок Id.
2. Результаты таблицей со статусами и фильтрами; не найдено/ошибка — отдельные строки.
3. Повторный поиск переиспользует вид; имя вида настраивается; при желании — вид на элемент.
4. Изоляция: другие связи скрываются в виде (best-effort), опционально скрываются прочие категории.
5. Секционный бокс с отступом и минимальным размером (защита от вырожденного/точечного bbox),
   камера ставится по диагонали бокса, затем `ZoomAndCenterRectangle`.
6. Обратная операция «Указать в модели» с копированием Id.
7. Id как `long` c guard'ами (R22/R23: отрицательные id из-за int32-усечения; R24+: `ElementId(long)`).
8. Незагруженные связи: показываются, предлагается загрузить, попадают в сводку.
9. Виды помечаются `CheckGroupMarker` («ПРОВЕРКА») — отдельная группа в Диспетчере проекта.
10. Немодальное окно, Fluent-тема, справка в браузере, локализация ленты ru/en, лог файла.

### Уточнения по итогам ревью

- Повторный поиск в другой связи **показывает** целевые связи заново (`UnhideElements`) и только
  потом скрывает остальные — иначе переиспользуемый вид оставался пустым.
- «Отдельный вид на каждый элемент» действительно создаёт вид на элемент (бокс вокруг него),
  повторный поиск фокусирует существующий вид; уникальность имени проверяется среди **всех** видов
  документа.
- Изоляция категорий запоминает скрытые плагином категории и восстанавливает только их; категория
  `OST_RvtLinks` не скрывается никогда.
- При смене активного документа без переоткрытия окна таблица результатов очищается, каталог
  источников перезагружается (окно реагирует на `Activated`), показ в 3D не выполняется по чужим
  координатам.
- `CameraDistanceFactor` из настроек убран (см. выше).

## Контракты

### Core (`BimContour.Revit.LinkedElementFinder.Core`, netstandard2.0, без Revit)

- `Ids/ElementIdListParser.Parse(string?, int maxCount = 1000)` → `ElementIdListParseResult`
  (`Ids`, `InvalidTokens`, `Truncated`).
- `Geometry/Point3`, `Geometry/Bounds3` (`Empty`, `IsEmpty`, `IsValid` (не вырожден),
  `Center`, `Size`, `Diagonal`, `Union`, `Padded`, `WithMinimumExtent`, `Transform(Affine3)`).
- `Geometry/Affine3` — аффинное преобразование (origin + базисы), конвертация из `Transform` в модуле.
- `Geometry/SectionBoxFitter.Fit(elementBox, padding, minimumExtent)`, `Union(boxes)`.
- `Geometry/CameraFit.ComputeEye(box, forward, up, distanceFactor)`.
- `Naming/ViewNameBuilder`: `Sanitize`, `Build(prefix, sourceName, id)`, `EnsureUnique(candidate, existing)`.
- `Results/LinkedElementStatus` (`Found`, `FoundWithoutGeometry`, `NotFound`, `Error`) + `IsFound()`.
- `Results/LinkedSearchRow` — строка результата (SourceKey, SourceName, IsHostDocument, ElementId,
  Status, ElementName, CategoryName, LevelName, UniqueId, Bounds, Message, HasBounds).
- `Results/SearchSummary` + `SearchSummaryCalculator.Calculate(rows)`.

### Revit-слой (`Services/Abstractions`)

- `LinkSourceItem` (Key, Name, IsHostDocument, IsLoaded) и `ILinkSourceCatalog`
  (`GetSources(Document)`, `TryLoad(Document, key, out error)`).
- `ILinkedElementSearchService.Search(Document, LinkedSearchRequest)` → `IReadOnlyList<LinkedSearchRow>`;
  запрос: HostDocument, SourceKeys, ElementIds. Один ряд на найденный элемент; для Id, не найденного
  ни в одном источнике — один ряд `NotFound`.
- `ILinkedElementViewService.Show(UIApplication, IReadOnlyList<LinkedSearchRow>, AppSettings)` →
  `ViewShowResult` (Success, ViewName, Message): находит/создаёт 3D-вид, ставит секционный бокс,
  камеру, скрывает лишние связи, помечает группу, активирует вид и зумит.
- `ILinkedElementPicker.Pick(UIApplication)` → `PickedLinkedElement?` (SourceKey, SourceName,
  ElementId, ElementName, CategoryName) или `null` при отмене.

Ключ источника: `"host"` для текущего документа, `"link:<ElementId типа связи>"` для связи (все
экземпляры одного типа делят документ). Ключ — единственное, что строка результата хранит про
источник: `Document`/`RevitLinkInstance` между контекстами не сохраняются.

### Поток

`StartupCommand` → `LinkedElementFinderManager.Run(uiApplication)` → `MainViewModel.Initialize`
(связи + настройки) → окно. Все обращения к Revit API из окна — через `RevitTaskExecutor.Post`
(внутри — `ExternalEvent`), результаты возвращаются в UI через `Dispatcher`.

### Файлы (владение)

| Область | Файлы |
|---|---|
| Lead | `Core/**`, `BimContour.Revit.LinkedElementFinder.Core.csproj`, `Services/**` (включая `Abstractions/**`), `Models/AppSettings.cs`, `Constants.cs`, `LinkedElementFinderPlugin.cs`, `Host.cs`, `Commands/StartupCommand.cs`, `Managers/LinkedElementFinderManager.cs`, `BimContour.Revit.LinkedElementFinder.csproj`, `icons.json`, `BimContour.Revit.slnx`, `BimContour.Revit.Host.csproj`, `Makefile`, `AGENTS.md`, `README.md`, `docs/specs/LinkedElementFinder.md` |
| ui-layer | `Views/**`, `ViewModels/**` |
| core-tests-docs | `tests/BimContour.Revit.LinkedElementFinder.Core.Tests/**`, `docs-for-user/**`, `docs/modules.md` |

## Правила (из AGENTS.md, критично)

- Revit API — только на Revit-потоке; UI-коллекции обновляются через `Dispatcher`.
- Id: `ElementId(long)`/`.Value` на R24+, `ElementId(int)`/`.IntegerValue` ниже; отрицательные id
  отбрасывать до `GetElement` (`< 0` → ошибка «некорректный Id»). `ToElement`/`GetElement` по
  отрицательному id бросает.
- Документы сравнивать только по `DocumentIdentity.Key`.
- Nice3point Toolkit/Extensions вместо сырого API, где есть эквивалент; сырой — где нет.
- Модуль не ссылается на чужие `*.Core` (seal). Core — только свой.
- Лента: панель `BimContourGroups.Model`, `BimContourPanel.GetOrCreatePanel` + `HasPushButton`,
  иконки `RibbonIcons.For<StartupCommand>()`, тексты `LocalizedText` + `IsRussian()`.
- Справка: `InstructionManager` в `Host`, `docs-for-user` копируется через `BimContour.Revit.Host.csproj`.
- Хранение: `JsonSettingsStore<AppSettings>("LinkedElementFinder")` в `C:\Users\Public\Documents\BimContour\LinkedElementFinder`.
- Логи: `AddLoggingDefaults(controlledApplication, "LinkedElementFinder")`.
- Не писать в модель ничего, кроме 3D-вида и его настроек (секционный бокс, скрытие связей/категорий) — одна транзакция.

## Приёмка

1. `make build` — зелёный (R22 по умолчанию; проверить также R24).
2. `make test` — зелёный, включая новые тесты парсера/геометрии/имён.
3. `make icons` — иконки модуля в `Resources/Icons`.
4. Справка `docs-for-user` и раздел в `docs/modules.md`.
5. Smoke в Revit не автоматизируется — отметить в коммите, что не выполнялся.
