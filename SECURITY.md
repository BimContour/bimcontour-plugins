# Security Policy

## Supported versions

The project supports the latest released version line of BimContour.Revit.
The current release supports Revit 2022–2027.

| Version | Supported |
| ------- | --------- |
| 1.0.x   | Yes       |
| < 1.0   | No        |

The project provides development builds from `main` as-is and does not support them for production use.

## Reporting a vulnerability

The project does not use public issues for security reports.
A reporter uses GitHub's private vulnerability reporting:

<https://github.com/BimContour/bimcontour-revit-plugins/security/advisories/new>

A report includes:

- the affected BimContour.Revit versions and Revit versions;
- the reproduction steps;
- the impact and a possible attack vector;
- sanitized logs or a minimal proof of concept, when available.

A reporter removes project data, customer names, model contents, credentials, tokens, and other sensitive information before sending a report.
The project reviews reports as capacity allows.
The project does not offer a bug bounty.

## Scope

In scope:

- the plugin modules, host add-in, and shared UI code in this repository;
- the MCP server and its local bridge;
- the installer produced by the release workflow;
- the build, sealing, and release scripts in this repository.

Out of scope:

- vulnerabilities in Autodesk Revit or in third-party NuGet packages, which are reported upstream;
- issues that require physical access to a machine or a compromised local account;
- test data and demo fixtures without real project data.
