---
id: BL-3066
title: Move the workflows off actions that need Node.js 20
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github]
requirement: NFR-006
created: 2026-12-28
completed: 2026-12-28
---
# BL-3066 — Move the workflows off actions that need Node.js 20

## Goal

No workflow uses an action built for Node.js 20, which GitHub calls deprecated and now runs on Node.js 24 by force.

## Context

Release run 52184562434 warns of it for `actions/checkout@v4`, `actions/setup-dotnet@v4` and `actions/upload-artifact@v4`. Also in use: `actions/download-artifact@v4` and `actions/cache@v4`. `coverage-gate.yml` and `gource.yml` already use `actions/checkout@v7`. Newest releases on 2026-12-28: checkout v7.0.1, setup-dotnet v6.1.0, upload-artifact v7.0.2, download-artifact v8.0.2. `NuGet/login@v1` was not in the warning; check it. The release publishes through these steps, so a changed default (artifact names, zipping, merging, hidden files, credentials) can break it only on the day of a release.

## Acceptance criteria

- [x] Each action's release notes between the old and the new major version were read; the Notes list each breaking change and what it means here.
- [x] Every workflow and composite action uses a version that runs on Node.js 24, and the .NET installed is still the newest 10.0 release.
- [x] A `ci.yml` run and a `release.yml` dry run passed with the change, with no Node.js 20 warning, and the dry run's artifacts have the same names and files as those of run 52174401393.

## Notes

Moved: `checkout` v4 to v7, `setup-dotnet` v4 to v6, `upload-artifact` v4 to v7, `download-artifact` v4 to v8, `cache` v4 to v6. `NuGet/login@v1` already runs on Node.js 24 and is unchanged. Only `uses:` lines changed; no job was renamed.

Breaking changes in the release notes, and what each means here:

- All of them: Node.js 24 needs Actions Runner 2.327.1 or newer. Every job runs on a GitHub-hosted runner, so nothing to do.
- `checkout` v6 keeps the persisted credential in a separate file. No workflow reads it from `.git/config`; `gource.yml` was already on v7.
- `checkout` v7 refuses fork pull request code under `pull_request_target` and `workflow_run`. No workflow uses either trigger.
- `setup-dotnet` v5 drops installer support for old .NET versions; only .NET 10 is installed here.
- `setup-dotnet` v5.4 and later require a full SDK version in `global.json` when `rollForward` is set. `10.0.401` with `latestFeature` is full, and still resolves to the `10.0` channel.
- `setup-dotnet` v6 and `cache` v6 are moved to ES modules; no input changed.
- `upload-artifact` v7 adds `archive: false` (default stays zipped). Artifact names, hidden-file exclusion and `if-no-files-found` are unchanged.
- `download-artifact` v5 changes the path of one artifact downloaded by ID. Every download here is by `name` or `pattern`.
- `download-artifact` v8 fails on a digest mismatch instead of warning, and no longer unzips a file that was not zipped on upload. Everything here is uploaded zipped.
- `download-artifact` v8 logs a `[DEP0005] Buffer()` deprecation line. It is not the Node.js 20 warning and nothing here can change it.

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
- 2026-12-28: Workflows changed on factory/bl-3066-work (6cc7e236b); dry run 52300492501 and CI run 52300482138 dispatched; everything but the Mac jobs, and the conformance jobs that wait on them, passed so far (win-arm64 passed on the second attempt after pwsh crashed inside setup-dotnet). Left in Doing, not landed, waiting for GitHub Macs.
- 2026-12-28: Doing -> Done. CI run 52300482138 and release dry run 52300492501 passed on every system, no Node.js 20 warning in either, artifacts the same as run 52174401393
