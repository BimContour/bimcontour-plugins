# bimcontour-plugins

Активные Revit-плагины BimContour на стеке Nice3point.Revit: один add-in `BimContour.Revit.Host` + модули-плагины. Состав модулей, сборка, UI-шаблон и gotcha — в [AGENTS.md](AGENTS.md); поведение каждого модуля (вкладки, статусы, настройки) — в [docs/modules.md](docs/modules.md).

- Установщик, версии и заметки к выпускам — [Releases](https://github.com/BimContour/bimcontour-plugins/releases).
- Сайт-каталог с описаниями плагинов — [BimContour/bimcontour-site](https://github.com/BimContour/bimcontour-site), опубликован на [GitHub Pages](https://bimcontour.github.io/bimcontour-site/).
- Проект ведётся в организации [BimContour](https://github.com/BimContour); правила участия и шаблоны issue — в [профильном репозитории](https://github.com/BimContour/.github).

## Логи и данные

Все логи и данные плагинов лежат в одной общей папке, разделённой по модулям (не зависит от версии Revit и сборки):

```
C:\Users\Public\Documents\BimContour\
├── Host\
│   ├── settings.json
│   └── logs\
├── AssignerClass\   (settings.json, Library\, logs\, Docs\)
├── FilterAssigner\  (settings.json, presets.json, logs\)
├── …               (по папке на каждый модуль)
```

Логи host — в `C:\Users\Public\Documents\BimContour\Host\logs\`:

- `BimContour.Revit.Host.log` — старт host, загрузка и запуск модулей-плагинов; сюда попадают ошибки вида «не удалось загрузить часть модулей».
- `BimContour.Exceptions.log` — все first-chance-исключения процесса Revit (главный инструмент при нативных крашах).
- `BimContour.TabIcon.log` — диагностика встраивания иконки на вкладку ленты «BimContour».
- `BimContour.TabColorizer.log` — диагностика окраски вкладок документов.

Если при загрузке плагина вышла ошибка — откройте `BimContour.Revit.Host.log` (вставьте путь `C:\Users\Public\Documents\BimContour\Host\logs` в адресную строку Проводника) и посмотрите строки с ошибкой. Этот же путь показывается в диалоге при сбое загрузки модулей.

## Окна плагинов (`BimContour.Revit.Ui`)

Общий UI-тулкит даёт Fluent-тему под Revit, окно-базу `PluginWindow` (немодальное, прячется вместо закрытия), заголовок `controls:PluginTitleBar` с кнопкой «Инструкция», стили таблиц (`FilterableTableStyle`) и персистенцию геометрии. Эталон — `BimContour.Revit.Sample`; пошаговый шаблон нового окна (заголовок, вкладки, таблица с фильтрами, справка, персистенция) — в [AGENTS.md, раздел «UI-шаблон окна плагина»](AGENTS.md#ui-шаблон-окна-плагина-bimcontourrevitui).

## Настройка ленты

Кнопка **«Настройка ленты»** находится в группе **«Основное»** рядом с кнопкой MCP-моста. Она принадлежит hot-reload-модулю `BimContour.Revit.RibbonSettings`, поэтому окно, таблица, фильтры и раскладка кнопок обновляются без перезапуска Revit. Окно разбито на две вкладки: «Плагины» (таблица плагинов вкладки «BimContour» — иконка, название, группа, формат на ленте, видимость — с фильтрами по столбцам и счётчиком «Показано X из Y») и «Порядок групп» (список групп с кнопками «Вверх»/«Вниз»). Группу можно менять, формат — крупная кнопка, маленькая кнопка или пункт в списке «Ещё» группы; снятая галочка видимости скрывает кнопку. Последний пункт списка **«Группа»** — **«+ создать новую группу»** — открывает ввод имени, добавляет пользовательскую группу и сразу переносит в неё выбранную кнопку; новая группа появляется в списке «Группа» у остальных плагинов. Изменения применяются сразу и сохраняются в `C:\Users\Public\Documents\BimContour\RibbonSettings\settings.json` (`HiddenRibbonButtons`, `RibbonButtonGroups`, `RibbonButtonFormats`, `RibbonCustomGroups`, `RibbonGroupOrder`); прежние настройки из `Host\settings.json` переносятся при первом запуске модуля. Кнопка **«Обновить панель»** пересканирует ленту и подхватывает новый hot-loaded модуль, **«Показать все»** / **«Скрыть все»** переключают весь набор плагинов сразу.

## Демо-данные

Публичная демо-версия не содержит значений из реальных проектов. Параметры, рабочие наборы и
типоразмеры по умолчанию используют нейтральные демо-имена (`Demo_…`). Значения в окнах плагинов
можно заменить на свои — применимость к конкретной модели проверяйте на её копии.

## Сборка

```powershell
dotnet build BimContour.Revit.slnx -c Debug.R22
```

Или через Makefile: `make build`, `make deploy`, `make seal`, `make test`, `make test-revit` (список — `make` без аргументов).

## Лицензия

Код распространяется по лицензии [MIT](LICENSE). Проверок лицензии, ключей активации и обращений к сервису лицензирования в плагинах нет.
