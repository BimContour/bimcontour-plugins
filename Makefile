# Makefile bimcontour-plugins — запускается из корня репозитория.
#
#   make            # список целей (help)
#   make build      # собрать без деплоя
#   make deploy     # собрать + задеплоить host в %AppData%\Autodesk\Revit\Addins\<год>
#   make seal       # Release-сборка + запечатывание модулей в единые DLL (как шаг CI)
#   make test       # юнит-тесты Core (без Revit)
#   make test-revit # тесты внутри Revit
#
# Версию Revit можно переопределить:  make build REVIT=25
#
# Требования: .NET SDK 10 (задан в global.json).

REVIT ?= 22

# Счётчик dev-сборок (файл .devstamp, gitignored): каждая Debug-сборка получает уникальный
# AssemblyVersion (см. Directory.Build.props), поэтому свежезагруженная через Addin Manager DLL
# имеет другую identity, чем уже загруженная в процесс Revit — итерироваться можно без рестарта
# Revit. Release/CI штамп не использует. Инкремент — на этапе разбора Makefile, одной
# PowerShell-командой без $-переменных: рецепты тогда свободны от shell-синтаксиса и работают
# одинаково из sh и из cmd (PowerShell).
DEV_STAMP := $(shell powershell -NoProfile -Command "Set-Content .devstamp (((Get-Content .devstamp -Raw -ErrorAction SilentlyContinue) -as [int]) % 65534 + 1); (Get-Content .devstamp -Raw).Trim()")

SLN            = BimContour.Revit.slnx
CORE_TESTS     = template/tests/BimContour.Revit.Sample.Core.Tests/BimContour.Revit.Sample.Core.Tests.csproj
MODEL_TESTS    = tests/BimContour.Revit.ModelInitializator.Core.Tests/BimContour.Revit.ModelInitializator.Core.Tests.csproj
PARAM_TESTS    = tests/BimContour.Revit.ParameterManager.Core.Tests/BimContour.Revit.ParameterManager.Core.Tests.csproj
TEP_TESTS      = tests/BimContour.Revit.Tep.Core.Tests/BimContour.Revit.Tep.Core.Tests.csproj
LEVEL_TESTS    = tests/BimContour.Revit.LevelParameter.Core.Tests/BimContour.Revit.LevelParameter.Core.Tests.csproj
ASSIGNER_TESTS = tests/BimContour.Revit.AssignerClass.Core.Tests/BimContour.Revit.AssignerClass.Core.Tests.csproj
FILTER_TESTS   = tests/BimContour.Revit.FilterAssigner.Core.Tests/BimContour.Revit.FilterAssigner.Core.Tests.csproj
ELEMENT_TESTS  = tests/BimContour.Revit.ElementLength.Core.Tests/BimContour.Revit.ElementLength.Core.Tests.csproj
CODES_TESTS    = tests/BimContour.Revit.CodeSchedules.Core.Tests/BimContour.Revit.CodeSchedules.Core.Tests.csproj
SECTION_TESTS  = tests/BimContour.Revit.SectionParameter.Core.Tests/BimContour.Revit.SectionParameter.Core.Tests.csproj
VALIDATOR_TESTS = tests/BimContour.Revit.ParameterValidator.Core.Tests/BimContour.Revit.ParameterValidator.Core.Tests.csproj
ROOMPURPOSE_TESTS = tests/BimContour.Revit.RoomPurpose.Core.Tests/BimContour.Revit.RoomPurpose.Core.Tests.csproj
LINKED_FINDER_TESTS = tests/BimContour.Revit.LinkedElementFinder.Core.Tests/BimContour.Revit.LinkedElementFinder.Core.Tests.csproj
DUPLICATE_TESTS = tests/BimContour.Revit.DuplicateFinder.Core.Tests/BimContour.Revit.DuplicateFinder.Core.Tests.csproj
MODELCOMPARE_TESTS = tests/BimContour.Revit.ModelComparer.Core.Tests/BimContour.Revit.ModelComparer.Core.Tests.csproj
WALLBYFACE_TESTS = tests/BimContour.Revit.WallByFace.Core.Tests/BimContour.Revit.WallByFace.Core.Tests.csproj
CUTOFF_TESTS   = tests/BimContour.Revit.Cutoff.Core.Tests/BimContour.Revit.Cutoff.Core.Tests.csproj
STUBCODE_TESTS = tests/BimContour.Revit.StubCode.Core.Tests/BimContour.Revit.StubCode.Core.Tests.csproj
SMARTCONTOUR_TESTS = tests/BimContour.Revit.SmartContour.Core.Tests/BimContour.Revit.SmartContour.Core.Tests.csproj
SMARTMARDemo_TESTS = tests/BimContour.Revit.SmartMarks.Core.Tests/BimContour.Revit.SmartMarks.Core.Tests.csproj
MULLION_MERGE_TESTS = tests/BimContour.Revit.MullionMerge.Core.Tests/BimContour.Revit.MullionMerge.Core.Tests.csproj
CURTAIN_WALL_ROUNDING_TESTS = tests/BimContour.Revit.CurtainWallRounding.Core.Tests/BimContour.Revit.CurtainWallRounding.Core.Tests.csproj
UI_CORE_TESTS  = template/tests/BimContour.Revit.Ui.Core.Tests/BimContour.Revit.Ui.Core.Tests.csproj
MCP_TESTS      = template/tests/BimContour.Revit.Mcp.Core.Tests/BimContour.Revit.Mcp.Core.Tests.csproj
REVIT_TESTS    = template/tests/BimContour.Revit.Sample.Tests/BimContour.Revit.Sample.Tests.csproj
MODEL_REVIT    = tests/BimContour.Revit.ModelInitializator.Tests/BimContour.Revit.ModelInitializator.Tests.csproj
PARAM_REVIT    = tests/BimContour.Revit.ParameterManager.Tests/BimContour.Revit.ParameterManager.Tests.csproj
LEVEL_REVIT    = tests/BimContour.Revit.LevelParameter.Tests/BimContour.Revit.LevelParameter.Tests.csproj
FILTER_REVIT   = tests/BimContour.Revit.FilterAssigner.Tests/BimContour.Revit.FilterAssigner.Tests.csproj
CODES_REVIT    = tests/BimContour.Revit.CodeSchedules.Tests/BimContour.Revit.CodeSchedules.Tests.csproj
ELEMENTVOLUME_TESTS = tests/BimContour.Revit.ElementVolume.Core.Tests/BimContour.Revit.ElementVolume.Core.Tests.csproj
ELEMENTVOLUME_REVIT = tests/BimContour.Revit.ElementVolume.Tests/BimContour.Revit.ElementVolume.Tests.csproj
UI_KIT_TESTS   = tests/BimContour.UI.Core.Tests/BimContour.UI.Core.Tests.csproj
UI_SNAPSHOT_TESTS = tests/BimContour.UI.SnapshotTests/BimContour.UI.SnapshotTests.csproj

WEB_SOLUTION   = web/BimContour.Web.slnx
WEB_GALLERY    = web/BimContour.Web.Gallery/BimContour.Web.Gallery.csproj
WEB_HOST       = web/BimContour.Web.Host/BimContour.Web.Host.csproj
WEB_TESTS      = web/BimContour.Web.Gallery.Tests

ICON_SERVICE = tooling/icon-service/IconService.csproj

# Инструменты агентной инженерии (см. раздел AGENTS.md)
SKILL_LINT    = node tooling/skill-lint/skill-lint.mjs .dsh/skills
XAML_LINT     = node tooling/xaml-pack-uri-lint/xaml-pack-uri-lint.mjs
CJK_LINT      = node tooling/cjk-lint/cjk-lint.mjs
ASSIGNER_EVAL = tooling/assigner-eval/AssignerEval.csproj
HARNESS_EVALS = npx --prefix tooling/agent-evals harness-evals

.DEFAULT_GOAL := help

.PHONY: help build deploy seal test test-revit clean icons icons-force \
        format format-check \
        lint-skills lint-xaml lint-cjk probe-core probe-core-task eval-assigner eval-assigner-dry \
        ui-tokens ui-tokens-check test-ui-snapshots \
        web-build web-gallery web-publish web-host web-install web-test web-snapshots-update

help: ## Показать список целей
	@grep -E '^[a-zA-Z_-]+:.*## ' $(MAKEFILE_LIST) | awk 'BEGIN {FS=":.*## "}; {printf "  \033[36m%-18s\033[0m %s\n", $$1, $$2}'

build: ## Собрать солюшен без деплоя и запуска Revit
	dotnet build $(SLN) -c Debug.R$(REVIT) -p:PublishAddin=false -p:LaunchRevit=false -p:DevStamp=$(DEV_STAMP)

deploy: ## Собрать и задеплоить host в Addins (версионный деплой, без запуска Revit)
	dotnet build $(SLN) -c Debug.R$(REVIT) -p:LaunchRevit=false -p:DevStamp=$(DEV_STAMP)

seal: ## Запечатать модули в единые DLL (Release-сборка + ILRepack, как шаг CI)
	dotnet build template/src/BimContour.Revit.Host/BimContour.Revit.Host.csproj -c Release.R$(REVIT) -p:LaunchRevit=false -p:DeployAddin=false
	powershell -NoProfile -ExecutionPolicy Bypass -File tooling/seal/seal-modules.ps1 \
		-PublishDir "template/src/BimContour.Revit.Host/bin/Release.R$(REVIT)/publish/BimContour.Revit.Host" \
		-RevitVersion "20$(REVIT)"

test: ## Юнит-тесты домена (Core, без Revit)
	dotnet test $(CORE_TESTS) -c Debug
	dotnet test $(MODEL_TESTS) -c Debug
	dotnet test $(PARAM_TESTS) -c Debug
	dotnet test $(TEP_TESTS) -c Debug
	dotnet test $(LEVEL_TESTS) -c Debug
	dotnet test $(ASSIGNER_TESTS) -c Debug
	dotnet test $(FILTER_TESTS) -c Debug
	dotnet test $(ELEMENT_TESTS) -c Debug
	dotnet test $(CODES_TESTS) -c Debug
	dotnet test $(SECTION_TESTS) -c Debug
	dotnet test $(VALIDATOR_TESTS) -c Debug
	dotnet test $(ROOMPURPOSE_TESTS) -c Debug
	dotnet test $(LINKED_FINDER_TESTS) -c Debug
	dotnet test $(DUPLICATE_TESTS) -c Debug
	dotnet test $(MODELCOMPARE_TESTS) -c Debug
	dotnet test $(WALLBYFACE_TESTS) -c Debug
	dotnet test $(CUTOFF_TESTS) -c Debug
	dotnet test $(STUBCODE_TESTS) -c Debug
	dotnet test $(SMARTCONTOUR_TESTS) -c Debug
	dotnet test $(SMARTMARDemo_TESTS) -c Debug
	dotnet test $(MULLION_MERGE_TESTS) -c Debug
	dotnet test $(CURTAIN_WALL_ROUNDING_TESTS) -c Debug
	dotnet test $(UI_CORE_TESTS) -c Debug
	dotnet test $(MCP_TESTS) -c Debug
	dotnet test $(ELEMENTVOLUME_TESTS) -c Debug
	dotnet test $(UI_KIT_TESTS) -c Debug

test-ui-snapshots: ## Скриншотные тесты BimContour.UI (WPF, светлая и тёмная темы)
	dotnet run --project $(UI_SNAPSHOT_TESTS) -c Debug -- --theme light
	dotnet run --project $(UI_SNAPSHOT_TESTS) -c Debug -- --theme dark

ui-tokens: ## Перегенерировать дизайн-токены из tooling/ui-tokens/tokens.json
	node tooling/ui-tokens/generate-ui-tokens.mjs

ui-tokens-check: ## Проверить, что сгенерированные дизайн-токены соответствуют JSON
	node tooling/ui-tokens/generate-ui-tokens.mjs --check

web-build: ## Собрать R&D web-решение (Blazor WASM, Razor-кит, WebView2 host)
	dotnet build $(WEB_SOLUTION) -c Debug

web-gallery: ## Запустить R&D-галерею Blazor WebAssembly (http://localhost:5144)
	dotnet run --project $(WEB_GALLERY) -c Debug --launch-profile http

web-publish: ## Опубликовать Blazor-галерею для WebView2
	dotnet publish $(WEB_GALLERY) -c Release -o web/artifacts/gallery

web-host: web-publish ## Открыть опубликованную галерею в WebView2-host
	dotnet run --project $(WEB_HOST) -c Debug

web-install: ## Установить зависимости Playwright для web-галереи
	npm.cmd --prefix $(WEB_TESTS) install

web-test: web-install ## Playwright-тест web-галереи (нужен Edge)
	npm.cmd --prefix $(WEB_TESTS) test

web-snapshots-update: web-install ## Обновить PNG-эталоны Playwright
	npm.cmd --prefix $(WEB_TESTS) run update

test-revit: ## Тесты внутри Revit
	dotnet test $(REVIT_TESTS) -c Debug.R$(REVIT)
	dotnet test $(MODEL_REVIT) -c Debug.R$(REVIT)
	dotnet test $(PARAM_REVIT) -c Debug.R$(REVIT)
	dotnet test $(LEVEL_REVIT) -c Debug.R$(REVIT)
	dotnet test $(FILTER_REVIT) -c Debug.R$(REVIT)
	dotnet test $(ELEMENTVOLUME_REVIT) -c Debug.R$(REVIT)
	dotnet test $(CODES_REVIT) -c Debug.R$(REVIT)

icons: ## Найти/сгенерировать иконки плагинов из open-source набора (mdi), лениво
	dotnet run --project $(ICON_SERVICE) -- --root .

icons-force: ## Перегенерировать все иконки принудительно
	dotnet run --project $(ICON_SERVICE) -- --root . --force

clean: ## Очистить артефакты сборки
	dotnet clean $(SLN) -c Debug.R$(REVIT)

format: ## Отформатировать код (dotnet format: whitespace + style + analyzers)
	dotnet format $(SLN)

format-check: ## Проверить, что код отформатирован (гейт CI)
	dotnet format $(SLN) --verify-no-changes --no-restore

lint-skills: ## Проверить скиллы .dsh/skills на соответствие спеки Agent Skills
	$(SKILL_LINT)

lint-xaml: ## Проверить XAML/CS: нет абсолютных pack-URI на сборки модулей
	$(XAML_LINT)

lint-cjk: ## Проверить src: нет китайских строковых литералов (портированный код MCP)
	$(CJK_LINT)

probe-core: ## Смоук-проба Core через harness-evals (Docker Desktop должен работать)
	$(HARNESS_EVALS) run --case core-smoke --agents claude-opus

probe-core-task: ## Задача-проба: агент добавляет юнит-тест в LevelParameter.Core.Tests
	$(HARNESS_EVALS) run --case core-add-test --agents claude-opus

eval-assigner: ## Eval AI-назначения кодов AssignerClass (нужен ASSIGNER_EVAL_API_KEY)
	dotnet run --project $(ASSIGNER_EVAL)

eval-assigner-dry: ## Показать промпты eval-кейсов без вызова провайдера
	dotnet run --project $(ASSIGNER_EVAL) -- --dry-run
