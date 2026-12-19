# Contributing to BimContour plugins

The repository accepts bug reports, feature requests, documentation fixes, and code contributions for the open-source BimContour plugin suite for Autodesk Revit and its installer.

## Before contributing

- The [Code of Conduct](CODE_OF_CONDUCT.md) applies to every community space.
- The reporting process in [SECURITY.md](SECURITY.md) handles security reports. Public issues do not contain security reports.
- A contributor searches existing issues before opening a new issue.
- Contributors write issues, pull requests, commit messages, and new public documentation in English. Product UI strings and in-app help may use Russian.

## Development environment

The build requires Windows, .NET SDK 10 (pinned in `global.json`), GNU Make, and PowerShell.
Revit-specific tests and UI checks require Autodesk Revit.
Most code builds and runs its unit tests without Revit.

The [Makefile](Makefile) lists the available targets.
The GitHub Actions job `build-and-test` runs `make build REVIT=24`, `make test`, `make format-check`, and the lint and design-token gates.
A pull request requires a green `build-and-test` check.

`make deploy` modifies the local Revit add-ins folder.
`make seal` produces a deployable Release payload without installing it.

## Change workflow

- A change starts from a feature branch based on `main`.
- A change stays focused. Tests and user documentation are updated when behavior changes.
- The relevant checks run before the pull request is opened.
- A change that requires Revit verification is described in the pull request with the verification that was not possible.
- The pull request references any related issue.

The branch ruleset `Protect main` enforces these conditions:

- Direct pushes to `main` are rejected.
- The required check is `build-and-test`.
- A pull request stays up to date with `main`.
- Merges preserve a linear history. Merge commits are disabled, and squash and rebase merges are available.
- The ruleset blocks force pushes and branch deletion.
- The project has one maintainer. The ruleset does not require a formal approval from a second reviewer.

The release-notes generator reads commit subjects.
The subject format is:

```text
<type>: <Module/area> — <summary>
```

The `<type>` value is `feat`, `fix`, `refactor`, `docs`, `test`, or `chore`.
The module name matches the affected plugin.
The subject stays under 72 characters.

## Prohibited content

The repository is public.
Commits, issues, and pull requests do not include:

- real Revit models, `.rvt` files, customer workbooks, or customer screenshots and logs;
- customer or project names, object names, model paths, element IDs, counts, or other production data;
- secrets, tokens, signing certificates (`.pfx`), private keys, `.env` files, or local settings;
- personal contact data of third parties.

Synthetic fixtures and the neutral demo values in the code (`Demo_…` parameter, type, and workset names) replace production values.
Public maintainer contacts published on the project site are the only intended contact data.

## License

The repository licenses contributions under the [MIT License](LICENSE).
