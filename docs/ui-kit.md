# BimContour.UI: чистый WPF-кит

`BimContour.UI` предоставляет WPF-компоненты и дизайн-токены без ссылок на Revit API.
Библиотека собирается для `net48` (Revit 2022–2024) и `net8.0-windows` (Revit 2025+) и использует WPF-UI 4.3.0 как Fluent-основу.

Кит пока не подключён к `BimContour.Revit.Ui` и не входит в payload Revit.
Плагины продолжают работать на существующих контролах `BimContour.Revit.Ui`; WPF-UI в решении обновлён до 4.3.0.

## Состав

| Проект | Назначение |
|---|---|
| `src/BimContour.UI.Core` | Дизайн-токены и headless-состояния; `netstandard2.0`, без WPF и Revit. |
| `src/BimContour.UI` | WPF-кит: словарь ресурсов, токены и компоненты; `net48` и `net8.0-windows`. |
| `gallery/BimContour.UI.Gallery` | WPF-галерея компонентов с переключателями темы и ширины окна. |
| `tests/BimContour.UI.Core.Tests` | Юнит-тесты headless-состояний. |
| `tests/BimContour.UI.SnapshotTests` | Рендер сцены галереи в PNG и сравнение с эталонами. |

## Команды

```bash
make build REVIT=24          # собрать решение, включая киты, галерею и снимки
make test                    # юнит-тесты, включая BimContour.UI.Core.Tests
make test-ui-snapshots       # сравнить PNG-эталоны в светлой и тёмной темах
make ui-tokens               # перегенерировать токены из JSON
make ui-tokens-check         # проверить, что сгенерированные токены соответствуют JSON
dotnet run --project gallery/BimContour.UI.Gallery/BimContour.UI.Gallery.csproj -c Debug
```

## Токены

Единственный источник дизайн-токенов — `tooling/ui-tokens/tokens.json`.
Генератор `tooling/ui-tokens/generate-ui-tokens.mjs` создаёт:

- `src/BimContour.UI.Core/Design/DesignTokens.g.cs` — C#-константы для метрик и ключей цветов;
- `src/BimContour.UI/Themes/DesignTokens.g.xaml` — `Double`, `Thickness`, `CornerRadius` и кисти-алиасы для WPF;
- `web/BimContour.Web/wwwroot/css/design-tokens.g.css` — CSS-переменные метрик для web-направления.

Цветовые токены — алиасы `SolidColorBrush` с `Color="{DynamicResource ...}"` на цветовые ресурсы WPF-UI.
Алиасы работают только при активном словаре темы WPF-UI и инициализированном системном акценте.
Хост должен обеспечить словарь темы (например, `<ui:ThemesDictionary/>`) и применить тему через `ApplicationThemeManager.Apply`; иначе цвет `AccentFillColorDefault` и акцентный рельс остаются пустыми.
Галерея и снимки используют именно эту схему.

Сгенерированные файлы не редактируют вручную.
Изменение токена начинается в `tokens.json` и заканчивается `make ui-tokens`; CI проверяет соответствие через `make ui-tokens-check`.

## Headless-состояния

`src/BimContour.UI.Core/State` содержит `StatusKind` и `StatusBannerState`.
`StatusBannerState.From(message, isError, isBusy)` применяет приоритет состояний: ошибка, занятость, пустое сообщение, обычное сообщение.
`StatusBanner` в WPF получает `State` из этого же правила и использует его в триггерах оформления, поэтому визуальное и невизуальное поведение совпадают.

Headless-типы не зависят от WPF и могут быть использованы веб- или Avalonia-рендерером.
Новая логика состояния помещается в `BimContour.UI.Core`, а не в code-behind контрола.

## Компоненты

| Компонент | Контракт |
|---|---|
| `StatusBanner` | Карточка уведомления с рельсом, значком ошибки и индикатором занятости. Свойства: `Message`, `IsError`, `IsBusy`, `IconSource`, `IsAnimated`; состояние доступно только для чтения через `State`. |
| `StepCard` | Карточка шага с заголовком и подсказкой `InfoHint`. Содержимое задаётся свойством `Body`. |
| `InfoHint` | Маркер `i` с пояснением в тултипе; свойство `Hint`. |
| `EmptyState` | Центрированная подсказка пустой таблицы. Свойства: `IsEmpty`, `Message`; контрол не перехватывает клики. |

Компоненты подключают ресурсы кита самостоятельно.
Приложению нужен только активный словарь темы WPF-UI; для общего использования стилей WPF-UI и кита можно смёржить `<themes:BimContourResources/>` в `Application.Resources` или в словарь окна.

## Gallery и снимки

`GalleryScene` — общая сцена галереи и скриншотного раннера.
Она показывает четыре состояния `StatusBanner`, карточки `StepCard`, `InfoHint` и `EmptyState` при ширине 760 и 1160 пикселей в светлой и тёмной темах.
Кнопки галереи переключают тему через `ApplicationThemeManager.Apply` и ширину окна.

`tests/BimContour.UI.SnapshotTests` рендерит `GalleryScene` через `RenderTargetBitmap` при 96 DPI.
Индикатор занятости в снимках статичен: раннер выставляет `StatusBanner.IsAnimated = false`.
Сравнение допускает разницу до 8 единиц на канал в 0,2 % пикселей.
Эталоны лежат в `tests/BimContour.UI.SnapshotTests/baselines`.

Обновление эталонов:

```bash
dotnet run --project tests/BimContour.UI.SnapshotTests/BimContour.UI.SnapshotTests.csproj -c Debug -- --theme light --update
dotnet run --project tests/BimContour.UI.SnapshotTests/BimContour.UI.SnapshotTests.csproj -c Debug -- --theme dark --update
```

Обновлённые PNG просматриваются как изображения до коммита.
Скриншотные тесты не входят в шаг CI `make test`; их запускают целью `make test-ui-snapshots`.

Web-направление R&D описано в [web-rd.md](web-rd.md); его Playwright-галерея использует другой набор эталонов и отдельное решение.

## Добавление компонента

1. Поведение, не зависящее от WPF, добавляется в `BimContour.UI.Core` и покрывается тестом.
2. Визуальная часть добавляется в `BimContour.UI` как `UserControl` с ресурсами кита.
3. Сценарий со всеми применимыми состояниями, светлой и тёмной темой и двумя ширинами добавляется в `GalleryScene`.
4. После визуальной проверки эталоны обновляются командой с `--update` и просматриваются.
5. Компонент оформляется отдельной задачей; существующие компоненты не переписываются в том же изменении.

## Границы

Кит не использует WinUI 3, XAML Islands и собственный рендерер.
Встроенные окна Revit остаются на WPF; веб-поверхности и отдельные приложения рассматриваются как отдельные R&D-направления.
Горячая перезагрузка `BimContour.UI` не настроена: проект не штампируется, в отличие от `BimContour.Revit.Ui`.
Перенос общих контролов из `BimContour.Revit.Ui` требует отдельного решения по identity сборки и загрузчику hot reload.
