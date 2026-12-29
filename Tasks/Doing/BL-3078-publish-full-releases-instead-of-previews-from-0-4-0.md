---
id: BL-3078
title: Publish full releases instead of previews from 0.4.0
priority: High
assignee: Claude
pipeline: docs
depends-on: []
touches: [DOWNLOAD.md, README.md, install.ps1, install.sh, .github/workflows/release.yml, Documentation/Product/Product-Overview.md, Documentation/Wiki/Running-The-Repository.md, Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md, Application/Surl.Console/README.md, Application/Surl.Mcp/README.md, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse.cs, Application/Surl.Cli.Help.UnitTests/AiHelpTextTests.cs]
requirement: none
created: 2026-12-29
completed:
---
# BL-3078 — Publish full releases instead of previews from 0.4.0

## Goal

Surl's next version is a full release, 0.4.0, and everything that tells people how to install Surl says so.

## Context

Stewart, 2026-12-29: "Change publishing from preview to released." `release.yml` already publishes a version without a hyphen as a full release, on GitHub and on nuget.org. What still says "preview" is the version rule and the installation texts, some of which are packed into the packages.

## Acceptance criteria

- [ ] The release steps say that versions are full releases from 0.4.0 on and how the next number is chosen.
- [ ] No installation command in the documents, the package READMEs or `--aihelp` asks for `--prerelease`.
- [ ] The pass-rate document has the rows for 0.4.0.
- [ ] Build clean, fast tests green.

## Notes

## Log

- 2026-12-29: Created.
- 2026-12-29: Backlog -> Doing.
