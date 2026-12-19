---
name: revit-live-bridge
description: >
  Work with the live, open Autodesk Revit model through the BimContour MCP bridge and diagnose why elements do or do not reach Power BI through Tangl.
  USE FOR: reading the open Revit document through the MCP tools (current view, elements, selection, filters, documents), switching the active document or the Revit session, running C# scripts (send_code) when the user enabled it, checking which elements are visible in the export 3D view, and explaining "element missing/wrong in Power BI" for the Revit → Tangl → Power BI pipeline.
  DO NOT USE FOR: authoring add-in code (use the revit-* skills), unsupervised send_code (it has full Revit rights and must be enabled by the user), or changes that belong in a plugin rather than in a live model.
license: MIT
---

# BimContour MCP bridge and the Revit → Tangl → Power BI pipeline

Use this when a user asks to inspect or fix an **open Revit model** ("MCP-мост открыт") or when Power BI shows
missing/wrong BIM elements. Full details and recipes: [`docs/live-revit-bridge-and-powerbi.md`](../../docs/live-revit-bridge-and-powerbi.md).

## Connect

- The bridge is the **BimContour MCP** plugin: «BimContour» tab → «Основное» → «MCP мост». It listens on loopback and
  speaks JSON-RPC; the AI client talks to it through `BimContour.Revit.Mcp.Server.exe`.
- The server reads the port and the session token from the per-session discovery files under
  `%LOCALAPPDATA%\BimContour\bridges\`. The token changes when Revit restarts: restart the MCP server too
  or every request answers `Unauthorized`.
- With several Revit windows open, `list_bridges` lists them and `select_bridge` picks the one the other
  calls go to; one live session is selected automatically. `--bridge <pid|id>` pins one in the client
  configuration.
- `list_commands` returns the tool surface of this session with `inputSchema`; `bridge_status` reports the port,
  the active language and the last requests (the same journal is in the plugin window).
- `list_documents` shows the open documents (`title`, `path`, `isActive`, `isReadOnly`, `isWorkshared`). Every tool
  works with the **active** document; the bridge cannot switch documents or check out worksets.

## What the bridge can and cannot do

- Reading: current view info/elements, selected elements, family types, `ai_element_filter`, model statistics,
  material quantities, room data, `list_documents`, `activate_document` — these run immediately.
- Changing: `create_*`, `delete_element`, `operate_element`, `color_splash`, `tag_*` and plugin skills. When
  modifying commands are allowed in the plugin settings they run immediately, without a confirmation dialog; a
  disabled switch means nothing was executed.
- Before changing, call `preview_command` (or `invoke_command` with `"dryRun": true`) — it estimates the impact from
  the arguments without executing.
- `send_code` runs arbitrary C# with the full rights of Revit. It works only after the user enables «Allow code
  execution» in the plugin settings; once enabled it runs immediately, without a separate confirmation in Revit.
  There is no sandbox. The script gets the active `Document` and may reach any open document through
  `document.Application.Documents`; it opens its own transactions (they are not grouped into the bridge's
  `MCP: …` undo step). Use it when no command or skill covers the operation, and keep the script read-only
  unless the user asked for a change.
- One command/script at a time: a «bridge is busy» answer means another operation is running.
  Modifying commands are grouped into one undo step (`MCP: <tool>`); the user saves and synchronizes afterwards.

## Worksharing and in-place knowledge (API level)

These are Revit API facts for implementing plugin commands, not calls the bridge can run today:

- `WorksharingUtils.CheckoutWorksets(doc, …)` = "make workset editable"; `doc.GetWorksetTable().SetActiveWorksetId(id)`
  controls which workset receives new elements; `Element.WorksetId` is read-only.
- `Workset.IsVisibleByDefault = false` is the usual reason elements never reach the export view (see below).
- In-place families have no level and cannot be created through the API — rebuild as system walls or loadable
  generic-model families per floor.
- Units: Revit internal values are feet, the model's parameters are in metres (`/0.3048`); never mix a level
  elevation (feet) with metre coordinates.
- `HOST_AREA_COMPUTED` / `HOST_VOLUME_COMPUTED` are readable only after the transaction commits.

## Why elements do not reach Power BI

1. Tangl exports **only elements visible in the 3D view `EXPORT_VIEW`** (+ rooms, levels, project info).
   A workset with `IsVisibleByDefault = false` is the usual culprit.
2. Tangl does not export empty parameters → the element arrives with `null` code/floor.
3. `СтатьяBIM` needs the exact type description (and `Demo_Описание` for glazing constructions); otherwise
   "Не определена BIM-статья". Code `999` = "Нерасчетные элементы" = excluded from articles.
4. `Pars.Площадь` on **generic models** is half of the total surface, not one cladding side — compare
   `HOST_AREA_COMPUTED` with the sum of the largest face per solid before promising quantities.
5. The facade page filters by a mapping table; the report may simply not show mapped-out rows.

## Before the user changes a model

- Prefer an existing plugin command/skill over a one-off manipulation; the journal shows what was called.
- Report exactly what changed, what stayed (e.g. originals marked `999`) and what the user must do next:
  **Save + Synchronize → re-export the model to Tangl from the `EXPORT_VIEW` view → Refresh Power BI**.
