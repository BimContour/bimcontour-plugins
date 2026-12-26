# bimcontour-plugins

Active BimContour plugins for Autodesk Revit use the Nice3point.Revit stack.
This repository contains the production plugin modules and the release installer. The host, hot reload, window and ribbon infrastructure, Sample, and MCP live in the [BimContour Revit Template](https://github.com/BimContour/bimcontour-revit-template).

Clone with `git clone --recurse-submodules https://github.com/BimContour/bimcontour-revit-plugins.git`. In an existing checkout, run `git submodule update --init --recursive` after switching branches or pulling. The `template/` submodule pins the platform revision used by the build. `BimContour.PluginModules.props` registers the module projects and their help content with the template host.
The module set, build process, UI template, and known issues are in [AGENTS.md](AGENTS.md).
Per-module behavior such as tabs, statuses, and settings is in [docs/modules.md](docs/modules.md).

- Installer, versions, and release notes: [Releases](https://github.com/BimContour/bimcontour-revit-plugins/releases).
- Plugin catalogue and user guides: [BimContour Revit Plugins on the organization portal](https://bimcontour.github.io/en/projects/bimcontour-revit-plugins/). Each plugin page includes the official description and the complete `docs-for-user` guide.
- Community: [Contributing](CONTRIBUTING.md), [Code of Conduct](CODE_OF_CONDUCT.md), and [Security Policy](SECURITY.md).

## Logs and data

Plugin logs and data share one folder, split by module.
The folder path is independent of the Revit version and build:

```text
C:\Users\Public\Documents\BimContour\
├── Host\
│   ├── settings.json
│   └── logs\
├── AssignerClass\   (settings.json, Library\, logs\, Docs\)
├── FilterAssigner\  (settings.json, presets.json, logs\)
├── …               (one folder per module)
```

The host logs are in `C:\Users\Public\Documents\BimContour\Host\logs\`:

- `BimContour.Revit.Host.log` contains host startup, module loading, and startup errors such as "failed to load some modules".
- `BimContour.Exceptions.log` contains all first-chance exceptions in the Revit process and is the main tool for diagnosing native crashes.
- `BimContour.TabIcon.log` contains diagnostics for embedding the icon on the BimContour ribbon tab.
- `BimContour.TabColorizer.log` contains diagnostics for coloring document tabs.

The `BimContour.Revit.Host.log` file contains error lines for a plugin that fails to load.
The log folder path appears in the dialog shown when modules fail to load.

## Plugin windows (`BimContour.Revit.Ui`)

The shared UI toolkit provides a Fluent theme for Revit, the `PluginWindow` base window, the `controls:PluginTitleBar` header with an Instruction button, table styles (`FilterableTableStyle`), and geometry persistence.
`PluginWindow` is modeless and hides instead of closing.
The reference implementation is `BimContour.Revit.Sample`.
The step-by-step template for a new window with a title bar, tabs, a filterable table, help, and persistence is in [AGENTS.md, UI template section](AGENTS.md#ui-шаблон-окна-плагина-bimcontourrevitui).

## Ribbon settings

The **Ribbon settings** button appears in the **General** group next to the MCP bridge button.
The module `BimContour.Revit.RibbonSettings` implements the window and supports hot reload.
The window, table, filters, and button layout update without a Revit restart.
The window has two tabs:

- **Plugins** — a table of the plugins on the BimContour tab with icon, name, group, ribbon format, and visibility, plus column filters and a "Showing X of Y" counter.
- **Group order** — a list of groups with Up and Down buttons that reorder the live ribbon panels.

The window changes a plugin group.
The ribbon format can be a large button, a small button, or an item in the group's More menu.
Clearing the visibility checkbox hides the button.
The last item in the **Group** list, **+ create new group**, prompts for a name, adds a custom group, and moves the selected button into it.
The new group appears in the Group list of every other plugin.
The module applies changes immediately and stores them in `C:\Users\Public\Documents\BimContour\RibbonSettings\settings.json` under the keys `HiddenRibbonButtons`, `RibbonButtonGroups`, `RibbonButtonFormats`, `RibbonCustomGroups`, and `RibbonGroupOrder`.
The first module start migrates previous settings from `Host\settings.json`.
The **Refresh panel** button rescans the ribbon and picks up a new hot-loaded module.
The **Show all** and **Hide all** buttons toggle the whole plugin set.

## Demo data

The public demo release contains no values from real projects.
Default parameters, worksets, and family types use neutral demo names (`Demo_…`).
The plugin windows accept custom values.
Validation uses a copy of the model.

## Build

The repository root provides this build command:

```powershell
dotnet build BimContour.Revit.slnx -c Debug.R22
```

The [Makefile](Makefile) exposes the `build`, `deploy`, `seal`, `test`, and `test-revit` targets.
Running `make` without arguments lists all targets.

## License

The project licenses the source code under the [MIT License](LICENSE).
The plugins contain no license checks, activation keys, or calls to a licensing service.
