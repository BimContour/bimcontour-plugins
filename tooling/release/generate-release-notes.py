#!/usr/bin/env python3
"""Generates GitHub Release notes for bimcontour-plugins.

The notes are the static intro from RELEASE_NOTES.md (installer instructions, with
{{VERSION}} substituted) followed by a changelog generated from the commits between the
previous release tag and the new one, grouped by change type and plugin module. The commit
subjects follow the convention "type: Module — message" (for example "fix: CodeSchedules — ...");
subjects without a known module prefix land in "General".

Usage: generate-release-notes.py <version> <tag> <previous-tag>
       previous-tag may be empty for the first release (the whole history is used).
"""

import re
import subprocess
import sys
from collections import OrderedDict

VERSION, TAG, PREV_TAG = sys.argv[1], sys.argv[2], sys.argv[3] if len(sys.argv) > 3 else ""

# Longest-first: "ParameterManager" must win over a hypothetical "Parameter" prefix.
MODULE_PREFIXES = [
    ("CurtainWallRounding", "CurtainWallRounding"),
    ("ModelInitializator", "ModelInitializator"),
    ("ParameterManager", "ParameterManager"),
    ("ParameterValidator", "ParameterValidator"),
    ("LevelParameter", "LevelParameter"),
    ("SectionParameter", "SectionParameter"),
    ("ElementLength", "ElementLength"),
    ("FilterAssigner", "FilterAssigner"),
    ("AssignerClass", "AssignerClass"),
    ("CodeSchedules", "CodeSchedules"),
    ("LinkedElementFinder", "LinkedElementFinder"),
    ("DuplicateFinder", "DuplicateFinder"),
    ("ModelComparer", "ModelComparer"),
    ("RoomPurpose", "RoomPurpose"),
    ("Sample", "Sample"),
    ("BimContour.Revit.Ui", "BimContour.Revit.Ui"),
    ("BimContour.Revit.Host", "Host"),
    ("Abstractions", "Abstractions"),
]

TYPE_HEADINGS = OrderedDict([
    ("feat", "## ✨ What's new"),
    ("fix", "## 🐛 Fixed"),
    ("perf", "## ⚡ Performance"),
])
OTHER_HEADING = "## 🛠 Other"

SUBJECT_RE = re.compile(r"^(feat|fix|perf|refactor|docs|build|ci|test|chore|style)(?:\([^)]*\))?!?: (.+)$")


def commit_subjects():
    # HEAD, not TAG: on workflow_dispatch the tag does not exist yet (gh release create
    # makes it after the notes are generated); on tag push HEAD equals the tag.
    rng = f"{PREV_TAG}..HEAD" if PREV_TAG else "HEAD"
    result = subprocess.run(
        ["git", "log", "--format=%s", "--no-merges", rng],
        check=True, capture_output=True, text=True,
        encoding="utf-8", errors="replace")
    return [line for line in result.stdout.splitlines() if line.strip()]


def parse_subject(subject):
    """Returns (type, module, message) for one commit subject."""
    match = SUBJECT_RE.match(subject)
    if not match:
        return "other", "General", subject
    ctype, rest = match.group(1), match.group(2).strip()

    module, message = "General", rest
    for name, title in MODULE_PREFIXES:
        # The module token must be a whole word: "LevelParameter — ...", "CodeSchedules: ...",
        # or the subject is exactly the module name.
        token = re.match(rf"^(?P<name>{re.escape(name)})(?P<sep>\s*[—:\-]+\s*|\s+|$)", rest)
        if token:
            module = title
            message = rest[token.end():].strip(" —:-")
            break

    return ctype, module, message


def build_changelog():
    sections = OrderedDict()  # heading -> {module: [messages]}
    for subject in commit_subjects():
        ctype, module, message = parse_subject(subject)
        heading = TYPE_HEADINGS.get(ctype, OTHER_HEADING)
        sections.setdefault(heading, OrderedDict()).setdefault(module, []).append(message)
    return sections


def render(sections):
    if not sections:
        return "## Changes\n\nNo code changes since the previous release.\n"

    if PREV_TAG:
        lines = [f"## Changes since {PREV_TAG}\n"]
    else:
        lines = ["## Changes\n"]

    for heading, modules in sections.items():
        lines.append(heading + "\n")
        for module, messages in modules.items():
            lines.append(f"### {module}\n")
            lines.extend(f"- {m}" for m in messages)
            lines.append("")
    return "\n".join(lines)


def intro():
    with open("RELEASE_NOTES.md", encoding="utf-8") as f:
        # Everything before the first "---" is the static intro template.
        head = f.read().split("---", 1)[0]
    return head.replace("{{VERSION}}", VERSION).strip()


if __name__ == "__main__":
    print(intro())
    print()
    print(render(build_changelog()).strip())
