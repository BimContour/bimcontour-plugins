# BimContour.Web: R&D-направление Blazor и WebView2

`BimContour.Web` — экспериментальный веб-кит: Razor-компоненты на Blazor с оформлением Fluent UI Blazor 5 и общими дизайн-токенами `BimContour.UI`.
Направление не входит в payload Revit и в main CI.
Базой выбран MIT-проект [microsoft/fluentui-blazor](https://github.com/microsoft/fluentui-blazor).

## Состав

| Проект | Назначение |
|---|---|
| `web/BimContour.Web` | Razor Class Library: `StatusBanner`, `StepCard`, `EmptyState`, стили и статические ресурсы; `net10.0`. |
| `web/BimContour.Web.Gallery` | Blazor WebAssembly-галерея компонентов; светлая и тёмная темы, узкая и широкая ширина. |
| `web/BimContour.Web.Host` | WPF-хост с WebView2: загружает опубликованную галерею из локальной папки через виртуальный хост; `net8.0-windows`. |
| `web/BimContour.Web.Gallery.Tests` | Playwright-тесты галереи с эталонными PNG; запуск через установленный Microsoft Edge. |
| `web/BimContour.Web.slnx` | Решение R&D-направления. |
| `web/Directory.Packages.props` | Версии пакетов web-направления; изолированы от версий основного решения. |

## Команды

```bash
make web-build              # собрать R&D-решение
make web-gallery            # запустить галерею на http://localhost:5144
make web-install            # установить зависимости Playwright
make web-test               # сравнить скриншоты Playwright с эталонами
make web-snapshots-update   # обновить эталоны Playwright
make web-publish            # опубликовать WASM-галерею в web/artifacts/gallery
make web-host               # опубликовать и открыть галерею в WebView2-хосте
```

Для `web-test` нужен установленный Microsoft Edge: конфигурация Playwright использует `channel: 'msedge'` и не скачивает браузер.
Сервер галереи Playwright запускает сам; уже запущенный сервер на `http://localhost:5144` переиспользуется.
Эталоны лежат в `web/BimContour.Web.Gallery.Tests/tests/screenshots`.

## Общие токены и состояния

Числовые токены из `tooling/ui-tokens/tokens.json` генератор экспортирует также в `web/BimContour.Web/wwwroot/css/design-tokens.g.css`.
`StatusBanner` использует `StatusBannerState` из `BimContour.UI.Core`, поэтому приоритет состояний error, busy, empty, normal одинаков для WPF и web.
Цвета компонентов web-кита заданы CSS-переменными с переключением по `body[data-theme="dark"]`; они не привязаны к WPF-ресурсам WPF-UI.
При развитии кита цветовые токены сводят к переменным Fluent UI Blazor.

## WebView2-хост

Хост раздаёт папку `wwwroot` опубликованной галереи через WebView2 `SetVirtualHostNameToFolderMapping` на `https://bimcontour.local`.
Путь берётся из первого аргумента, переменной `BIMCONTOUR_WEB_WWWROOT` или поиска `web/artifacts/gallery/wwwroot` вверх от каталога приложения.
После загрузки заголовок окна повторяет `document.title` страницы.
Для работы хоста требуется установленный WebView2 Runtime.
`web-host` запускает опубликованную версию; `web-gallery` запускает dev-сервер без WebView2.

## Границы

Галерея — R&D-проверка подхода, а не поставляемый companion-продукт.
Fluent UI Blazor 5 требует .NET 9 или 10, поэтому web-кит собирается под `net10.0`; хост-оболочка собирается под `net8.0-windows`.
Встраивание в окна Revit, мост к Revit API и горячая перезагрузка не реализованы.
Целевой вариант эксплуатации — далее отдельный companion или WebView2-поверхность поверх статической WASM-сборки.
