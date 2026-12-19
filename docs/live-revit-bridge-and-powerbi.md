# Живая модель Revit через MCP-мост BimContour и конвейер Revit → Tangl → Power BI

Практический опыт работы с **открытой моделью Revit через MCP-мост BimContour** и с цепочкой
**Revit → плагин Tangl → облако Tangl → Power BI**.
Документ — для агентов и разработчиков, которым нужно читать живую модель и объяснять, почему элементы
«не приходят» в отчёт.

## 1. MCP-мост BimContour: подключение и возможности

- Плагин **«MCP мост»** (вкладка «BimContour» → группа «Основное») поднимает локальный JSON-RPC-мост на
  `127.0.0.1`; порт по умолчанию `8080`, фактический — в файле обнаружения.
- Посредник ИИ-клиента — `BimContour.Revit.Mcp.Server.exe`:
  `%APPDATA%\Autodesk\Revit\Addins\BimContour.Revit.Mcp.Server\`. Каждый запущенный Revit публикует свой
  файл в `%LOCALAPPDATA%\BimContour\bridges\` (порт, токен, pid, версия Revit); сервер видит все сессии.
  Если жива одна — работает с ней, если несколько — `list_bridges` показывает окна, `select_bridge`
  выбирает нужное. После рестарта Revit токен меняется, сервер нужно перезапустить.
- Инструменты сессии — `list_commands` (точный список и `inputSchema`) и `bridge_status` (порт, состояние,
  последние запросы). Чтение: `get_current_view_info`, `get_current_view_elements`, `get_selected_elements`,
  `get_available_family_types`, `ai_element_filter`, `analyze_model_statistics`, `get_material_quantities`,
  `export_room_data`, `list_documents`, `activate_document`. Изменение: `create_*`, `delete_element`,
  `operate_element`, `color_splash`, `tag_walls`, `tag_rooms`, навыки плагинов (например, `skill_cutoff_audit`)
  и `send_code` — произвольный C# с полными правами Revit (в профиле «Режим силы» включён по умолчанию;
  выключается галочкой «Разрешать выполнение C#-кода (send_code)» на вкладке «Команды» или другим профилем и запускается сразу; компилируется
  в stdio-сервере, в Revit приходят только байты).
- Обычные команды работают с **активным** документом выбранной сессии; какие документы открыты и какой
  активный — `list_documents` (`title`, `path`, `isActive`, `isReadOnly`, `isWorkshared`). Неактивный документ
  делает активным `activate_document` (путь или заголовок); `send_code` получает `Document` и может через
  `document.Application.Documents` работать с любым документом сессии без переключения. При нескольких окнах
  Revit сначала выбирается сессия (`list_bridges` → `select_bridge`).
- Перед изменением: `preview_command` (или `invoke_command` с `"dryRun": true`) возвращает оценку по аргументам.
  Изменяющие команды выполняются сразу, если разрешены на вкладке «Команды»; выключенный переключатель
  возвращает агенту понятную ошибку, и команда не выполняется.
- Транзакции открывает сама команда; мост группирует их в одну отмену (`MCP: <инструмент>`): одно действие
  агента — один Ctrl+Z. Транзакции скрипта `send_code` — на совести скрипта: своих имён и общей группы у них нет.
- **Ограничения:** `send_code` включается галочкой «Разрешать выполнение C#-кода (send_code)» на
  вкладке «Команды» (в «Режиме силы» она включена по умолчанию), работает без песочницы (права пользователя Revit) и запускается сразу; выкуп рабочих наборов
  командой моста не выполняется (через `send_code` — можно, вызвав API напрямую). Кадр ограничен 16 МБ,
  ответ клиента ждёт до 15 минут, одновременно выполняется одна команда/скрипт. Подробности — `docs-for-user`
  плагина MCP (вкладка «Инструкция»).

## 2. Работа с worksharing (API-механика)

Командой моста выкуп набора не выполняется — он делается в Revit UI, через `send_code` (при включённой
настройке) или командой плагина. Ниже — API-механика, которая нужна для реализации таких команд и для
понимания, почему элементы не попадают в выгрузку.

- Выкуп набора: `WorksharingUtils.CheckoutWorksets(doc, new List<WorksetId> { new WorksetId(123) })` —
  эквивалент «Сделать рабочий набор редактируемым». До выкупа `Workset.IsEditable == false`.
- Набор для новых элементов: `doc.GetWorksetTable().SetActiveWorksetId(id)`.
- `Workset.IsVisibleByDefault` — **глобальная** видимость набора; именно она решает, попадут ли элементы в 3D-вид
  выгрузки (см. §3) и, значит, в Power BI.
- `Element.WorksetId` — read-only: перенести элемент между наборами через API нельзя.
- `doc.Delete(ids)` возвращает **много** id (вместе с зависимыми/внутренними элементами in-place-моделей) — это нормально,
  но перед удалением проверять, что модель не «худеет» сильнее ожидаемого (сверка количества по категориям).

## 3. Tangl: как элементы попадают в Power BI

Power BI читает данные **из облака Tangl**, а туда они попадают выгрузкой из Revit плагином Tangl.

- Выгрузка идёт **по 3D-виду** (`view_3d=ВЫГРУЗКА_TANGL`): в Tangl попадают **только элементы, видимые в этом виде**
  (+ помещения, уровни, сведения о проекте; модельные группы не выгружаются).
  Настройки: `%APPDATA%\Tangl\Revit\TanglExportRevit.cfg`; логи: `%APPDATA%\Tangl\Revit\logs\*.log`.
- Практическое следствие: **скрытый рабочий набор** (`IsVisibleByDefault = false`) или скрытая категория/фильтр вида —
  элементы просто отсутствуют в отчёте. Проверка: `new FilteredElementCollector(doc, viewId)` возвращает ровно то,
  что видно в виде; сравнить с составом выгрузки по категориям.
- Настройки, из-за которых «теряются» данные: `ExportEmptyParameters` (пустые параметры не пишутся вообще),
  `MinSolidVolumeToExport` (мелкие солиды отбрасываются), `ExportOnlyVisibleGeometry`, выгрузка связей.
- API Tangl (для проверки, что реально лежит в облаке):
  - `GET https://platform.tangl.cloud/api/app/metaModelsList/{companyId}` — модели и версии (`Bearer`-токен);
  - `POST https://cache.tangl.cloud/api/app/modelsCache/{modelVersionId}/getTable?updateIfError=true`,
    тело — JSON-массив **полных** имён свойств (`Pars.Тип.Pars['Описание по классификатору']`, `Pars['Demo_Номер этажа']`, …).
  - Токен и `companyId` — в `TanglExportRevit.cfg` (`Auth.AccessToken`, `Auth.SelectedCompanyId`).

## 4. Power BI: отчёт и его «ворота»

- Модель Import, таблица `BIM_Данные` = результат `TanglCloud.ElementsByModelGuidsOrNames(companyId, {имена моделей}, {свойства})`
  (модели ищутся **по имени**, берутся последние версии), затем схема жёстко урезается списком `ОбязательныеПоля`
  (набор колонок): новый/переименованный параметр молча станет `null`.
- Ключевые вычисляемые колонки:
  - `СтатьяBIM` — по `Pars.Тип.Pars['Описание по классификатору']` (плюс `Pars.Demo_Описание`, `Category`, `Demo_Назначение`,
    признак ПЧ). Ветки по описанию типа, **без** категории: «заполнение витражей: стеклопакеты / стемалит / вентстворки /
    окна с открыванием / вентрешетки»; по `Demo_Описание` + описанию типа — «витражные конструкции: первые/типовые этажи».
    Несовпадение текста ровно — `BLANK()` и статус «Не определена BIM-статья».
  - `Объем` — метрика статьи: для «Стен» обычно `Pars.Площадь`; для окон — `(Boundings.Top − Boundings.Bottom) × Pars.Ширина`
    ; есть ветки по `Materials.0.Volume`, массе погонного метра и т.п.
  - `Статус` — «Учтен» / «Не определена BIM-статья» / «Нет ключа» / «Нет расчетного объема» / «Не участвует».
  - Фасадная страница фильтрует строки по меппингу; «пропавший» элемент часто просто не в меппинге.
- Код-заглушка **`999`** («Нерасчетные элементы») — штатный способ вывести элемент из расчёта: пишется в
  **тип**-параметр «Код по классификатору»; «Описание по классификатору» подставляется автоматически. В модели так
  помечены окна/импосты, так же гасим исходные/служебные элементы.
- PBIX для диагностики: PBIR-формат (`Report/definition/**/*.json`) + DataModel (читать `pbixray`: таблицы, DAX, данные).
- «В запросах есть ожидающие изменения, которые не были применены» — правится `Применить изменения`; если не применяется —
  проверить учётные данные коннектора Tangl, блокировку файла (сеть/SharePoint), соответствие версии Power BI Desktop
  версии, которой создан PBIX.

## 6. Рецепты API (для `send_code`, команд и навыков)

Фрагменты ниже — проверенная API-механика. Их можно выполнить через `send_code` (при включённой настройке)
либо реализовать командой или навыком плагина — тогда они вызываются инструментом моста.

### Дуговые стены по геометрии

```csharp
var plane = Plane.CreateByNormalAndOrigin(XYZ.BasisZ, new XYZ(cx/M, cy/M, lvl.Elevation));
var arc   = Arc.Create(plane, rMid/M, a0, a1);            // a0/a1 — МИРОВЫЕ углы (atan2 вершин), не параметры дуг
var w = Wall.Create(doc, arc, wallType.Id, lvl.Id, h/M,
                    zmin/M - lvl.Elevation,                // offset: zmin — в метрах, Elevation — в ФУТАХ!
                    false, false);
```

- Толщина и тип: `WallType.Duplicate(...)`, `cs.SetLayerWidth(0, t/M)`, `type.SetCompoundStructure(cs)`;
  параметр «Код по классификатору» у типа → «Описание по классификатору» подставляется автоматически.
- Направление/углы: для криволинейных граней брать `Face.EdgeLoops` → `Edge.AsCurve() as Arc` → `GetEndPoint`,
  `Evaluate(0.5)`; `Arc.StartAngle/EndAngle` в Revit API 2022 недоступны.

### Семейства по этажам из in-place-геометрии

```csharp
var famDoc = doc.Application.NewFamilyDocument(@"…\Метрическая система, типовая модель.rft");
using (var ft = new Transaction(famDoc, "geom")) {
    ft.Start();
    foreach (var s in solidsOfFloor) {
        var moved = SolidUtils.CreateTransformed(s, Transform.CreateTranslation(new XYZ(0, 0, -lvl.Elevation)));
        FreeFormElement.Create(famDoc, moved);            // геометрия семейства в мировых координатах минус отметка уровня
    }
    ft.Commit();
}
famDoc.SaveAs(rfaPath); famDoc.Close(false);
doc.LoadFamily(rfaPath, out Family fam);                  // в транзакции проекта
var sym = doc.GetElement(fam.GetFamilySymbolIds().First()) as FamilySymbol;
if (!sym.IsActive) sym.Activate();
sym.LookupParameter("Код по классификатору").Set("11.01.01");
var inst = doc.Create.NewFamilyInstance(new XYZ(0, 0, lvl.Elevation), sym, lvl,
                                        Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
inst.get_Parameter(BuiltInParameter.INSTANCE_ELEVATION_PARAM).Set(0);   // иначе отметка от уровня удваивается!
```

- Площадь/объём (`HOST_AREA_COMPUTED`/`HOST_VOLUME_COMPUTED`) читать **после** коммита — внутри транзакции они 0.
- Отбор солидов по этажу — по вершинам граней (`Face.EdgeLoops`), а не по `Solid.GetBoundingBox()` (локальные координаты)
  и не по `Element.get_BoundingBox(null)` у in-place/семейств (бывает неадекватен).

### Пометить элемент/тип «999»

```csharp
type.LookupParameter("Код по классификатору").Set("999");     // «Описание по классификатору» станет «Нерасчетные элементы»
elem.LookupParameter("Demo_Код по классификатору").Set("999");
```

Проверка: новые элементы видны в `EXPORT_VIEW`; площади/объёмы совпадают с исходной геометрией по этажам.

## 7. Чеклист «элемент не приходит / приходит криво в Power BI»

1. **Виден ли в `EXPORT_VIEW`**: проверить скрытые рабочие наборы/категории/фильтры и 3D-границу вида
   (`FilteredElementCollector(doc, viewId)`).
2. **Есть ли код/описание по классификатору** у типа и, если нужно, у экземпляра; пустые параметры Tangl не выгружает.
3. **Подходит ли описание под ветку `СтатьяBIM`** (точный текст; `Demo_Описание` для витражных конструкций),
   есть ли `Ключ` по статье.
4. **Есть ли метрика** (`Pars.Площадь`/`Pars.Объем`/`Pars.Ширина`); для «обобщённых моделей» площадь = половина поверхности.
5. **Не съедает ли страница/фильтр** (фильтры страницы/визуалов и меппинг фасадов).
6. **Свежесть**: последняя версия модели в Tangl (`Last Versions`) и Refresh отчёта; локальная копия PBIX может быть старой.

## 8. Ловушки (собраны на ошибках Revit API)

| Симптом | Причина / решение |
|---|---|
| `Execute` падает на `doc.Regenerate()` | regenerate только внутри транзакции |
| `Workset.IsEditable == false` | выкупить: `WorksharingUtils.CheckoutWorksets` |
| Новые элементы не в том наборе | `GetWorksetTable().SetActiveWorksetId(id)` |
| Семейство «съехало» по Z на высоту уровня | `INSTANCE_ELEVATION_PARAM = 0` после `NewFamilyInstance` |
| Стена «съехала» по Z на 2×уровень | перепутаны метры и футы в offset (`zmin/M - level.Elevation`) |
| Дубли в PBI после правок | исходные элементы не помечены `999` |
| «Площадь» у обобщённой модели больше ожидаемой | `HOST_AREA_COMPUTED` = половина поверхности, а не одна сторона |
| Отчёт «не видит» элемент | элемент скрыт в виде выгрузки / нет кода / `999` / нет ключа статьи |
| `Definitions.Create` на ФОП в ANSI/cp1251 | API дописывает новое определение строкой в UTF-16LE, файл становится смешанным и `OpenSharedParameterFile` падает `Error in readParamDatabase`; лечится восстановлением файла. `ElementVolume` больше не пишет в ФОП проекта: параметр проекта создаётся из собственного файла определений плагина (см. [specs/ElementVolume.md](specs/ElementVolume.md)) |
| `Параметр read-only` при Set | `Описание по классификатору` вычисляется из кода; площадь/объём встроенные |
| `Element.WorksetId` нельзя присвоить | read-only; перенос между наборами только в UI |
| `doc.Delete` вернул сотни id | удалились зависимые/внутренние элементы — сверять категории «до/после» |

## 9. Артефакты и пути

- MCP-мост BimContour: файл обнаружения `%LOCALAPPDATA%\BimContour\mcp-bridge.json` (порт, токен сессии, pid,
  версия Revit); окно плагина — состояние, команды, навыки, журнал; данные модуля — `C:\Users\Public\Documents\BimContour\Mcp\`.
- Сервер MCP: `%APPDATA%\Autodesk\Revit\Addins\BimContour.Revit.Mcp.Server\`.
- Tangl: `%APPDATA%\Tangl\Revit\TanglExportRevit.cfg`, `logs\`; локальные ZIP-выгрузки — во временных папках (`%TEMP%`).
- Данные плагинов BimContour: `C:\Users\Public\Documents\BimContour\<Модуль>\`.
