#!/usr/bin/env node
/**
 * skill-lint — валидатор SKILL.md в .dsh/skills.
 *
 * Проверяет соответствие открытой спеки Agent Skills (agentskills.io), правила
 * S001–S008. Спека принимает space-delimited `allowed-tools`; Claude Code
 * использует comma-delimited — оба принимаются, запятая даёт предупреждение
 * о непереносимости на другие платформы (Codex, Gemini CLI, Cursor).
 *
 * Использование: node tooling/skill-lint/skill-lint.mjs .dsh/skills
 * Exit code: 1 при ошибках (не при предупреждениях).
 */
import { readdirSync, readFileSync, statSync } from "node:fs";
import { join, basename } from "node:path";

const NAME_RE = /^[a-z0-9]+(-[a-z0-9]+)*$/; // S001: kebab-case
const NAME_MAX = 64; // S002
const DESCRIPTION_MIN = 10; // S003: не пустой, внятный
const DESCRIPTION_MAX = 1024; // S004

const roots = process.argv.slice(2);
if (roots.length === 0) {
  console.error("usage: node skill-lint.mjs <skills-dir> [<skills-dir> ...]");
  process.exit(2);
}

const errors = [];
const warnings = [];
const infos = [];
const seenNames = new Map(); // name -> path

function listSkillFiles(dir) {
  const found = [];
  const walk = (path) => {
    for (const entry of readdirSync(path, { withFileTypes: true })) {
      if (!entry.isDirectory()) continue;
      const full = join(path, entry.name);
      const skillFile = join(full, "SKILL.md");
      try {
        if (statSync(skillFile).isFile()) found.push(skillFile);
      } catch {
        // нет SKILL.md — обычная вложенная папка (references/ и т.п.), пропускаем
      }
      walk(full);
    }
  };
  walk(dir);
  return found;
}

function parseFrontmatter(text) {
  if (!text.startsWith("---\n") && !text.startsWith("---\r\n")) {
    return { fields: new Map(), body: text, error: "нет открывающего фронтматтера «---»" };
  }
  const rest = text.slice(text.indexOf("\n") + 1);
  const close = rest.search(/^---\s*$/m);
  if (close < 0) return { fields: new Map(), body: rest, error: "фронтматтер не закрыт («---» не найден)" };

  const raw = rest.slice(0, close);
  const body = rest.slice(close).replace(/^---\s*$\s*/m, "");
  const fields = new Map();
  const lines = raw.split(/\r?\n/);

  for (let i = 0; i < lines.length; i++) {
    const match = /^([A-Za-z0-9_-]+)\s*:\s*(.*)$/.exec(lines[i]);
    if (!match) continue;

    let value = match[2].trim();

    // Folded/литеральный скаляр (description: > или |) — значение продолжают
    // следующие строки с отступом; пустые строки внутри скаляра пропускаем.
    if (value === ">" || value === "|") {
      const parts = [];
      while (i + 1 < lines.length && (lines[i + 1].trim() === "" || /^[ \t]/.test(lines[i + 1]))) {
        i++;
        if (lines[i].trim() === "") continue;
        parts.push(lines[i].trim());
      }

      value = parts.join(value === ">" ? " " : "\n");
    }

    fields.set(match[1], value);
  }

  return { fields, body, error: null };
}

function lint(skillFile) {
  const dirName = basename(skillFile.replace(/[\\/]SKILL\.md$/, ""));
  const text = readFileSync(skillFile, "utf8");
  const { fields, body, error } = parseFrontmatter(text);
  const label = skillFile.replace(/\\/g, "/");

  if (error) {
    errors.push(`${label}: ${error}`);
    return;
  }

  // S001–S002: name
  const name = fields.get("name");
  if (!name) errors.push(`${label}: нет обязательного поля name`);
  else if (!NAME_RE.test(name)) errors.push(`${label}: name «${name}» не kebab-case (regex ${NAME_RE})`);
  else if (name.length > NAME_MAX) errors.push(`${label}: name длиннее ${NAME_MAX} символов`);

  // S003–S004: description
  const description = fields.get("description");
  if (!description) errors.push(`${label}: нет обязательного поля description`);
  else if (description.trim().length < DESCRIPTION_MIN)
    errors.push(`${label}: description короче ${DESCRIPTION_MIN} символов`);
  else if (description.length > DESCRIPTION_MAX)
    errors.push(`${label}: description длиннее ${DESCRIPTION_MAX} символов`);

  // S005: тело после фронтматтера
  if (body.trim().length === 0) errors.push(`${label}: пустое тело после фронтматтера`);

  // S006: allowed-tools — оба формата валидны, запятая непереносима
  const allowedTools = fields.get("allowed-tools");
  if (allowedTools !== undefined) {
    if (allowedTools.trim() === "") errors.push(`${label}: allowed-tools пустой`);
    else if (allowedTools.includes(","))
      warnings.push(`${label}: allowed-tools через запятую — формат Claude Code; спека (S006) использует пробелы`);
  }

  // S007: дубликаты имён
  if (name) {
    const other = seenNames.get(name);
    if (other) errors.push(`${label}: имя «${name}» дублируется (${other.replace(/\\/g, "/")})`);
    else seenNames.set(name, label);
  }

  // S008: имя папки == name (информация; расхождение допустимо для plugin-скиллов)
  if (name && dirName !== name) infos.push(`${label}: папка «${dirName}» не совпадает с name «${name}»`);
}

const files = roots.flatMap(listSkillFiles).sort();
if (files.length === 0) {
  console.error("не найдено ни одного SKILL.md");
  process.exit(2);
}

for (const file of files) lint(file);

for (const line of [...errors, ...warnings, ...infos]) console.log(line);

console.log(`\nпроверено скиллов: ${files.length}; ошибок: ${errors.length}; предупреждений: ${warnings.length}`);
process.exit(errors.length > 0 ? 1 : 0);
