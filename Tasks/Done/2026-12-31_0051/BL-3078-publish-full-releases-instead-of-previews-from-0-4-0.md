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
completed: 2026-12-29
---
# BL-3078 — Publish full releases instead of previews from 0.4.0

## Goal

Surl's next version is a full release, 0.4.0, and everything that tells people how to install Surl says so.

## Context

Stewart, 2026-12-29: "Change publishing from preview to released." `release.yml` already publishes a version without a hyphen as a full release, on GitHub and on nuget.org. What still says "preview" is the version rule and the installation texts, some of which are packed into the packages.

## Acceptance criteria

- [x] The release steps say that versions are full releases from 0.4.0 on and how the next number is chosen.
- [x] No installation command in the documents, the package READMEs or `--aihelp` asks for `--prerelease`.
- [x] The pass-rate document has the rows for 0.4.0.
- [x] Build clean, fast tests green.

## Notes

- `release.yml` needed no change: a tag without a hyphen already makes a full release, and its row lookup finds the five 0.4.0 rows. The installers take the newest release of any kind, so they need none either.
- `DOWNLOAD.md`'s, `README.md`'s and the product overview's 'newest version' lines change after the release, as step 7 of the release steps says.
- Whole solution on Windows: 0 warnings; 109 projects, 41,702 passed, 0 failed, 13 skipped.

- Later on 2026-12-29 Stewart chose 1.0.0 as the first full release instead of 0.4.0; the rows, the documents and the version rule now say 1.0.0.

## Log

- 2026-12-29: Created.
- 2026-12-29: Backlog -> Doing.
- 2026-12-29: Doing -> Done. Version rule, install instructions and 0.4.0 rows are in; whole fast suite green.
