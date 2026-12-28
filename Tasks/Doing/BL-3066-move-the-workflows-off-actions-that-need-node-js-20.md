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
completed:
---
# BL-3066 — Move the workflows off actions that need Node.js 20

## Goal

No workflow uses an action built for Node.js 20, which GitHub calls deprecated and now runs on Node.js 24 by force.

## Context

Release run 52184562434 warns of it for `actions/checkout@v4`, `actions/setup-dotnet@v4` and `actions/upload-artifact@v4`. Also in use: `actions/download-artifact@v4` and `actions/cache@v4`. `coverage-gate.yml` and `gource.yml` already use `actions/checkout@v7`. Newest releases on 2026-12-28: checkout v7.0.1, setup-dotnet v6.1.0, upload-artifact v7.0.2, download-artifact v8.0.2. `NuGet/login@v1` was not in the warning; check it. The release publishes through these steps, so a changed default (artifact names, zipping, merging, hidden files, credentials) can break it only on the day of a release.

## Acceptance criteria

- [ ] Each action's release notes between the old and the new major version were read; the Notes list each breaking change and what it means here.
- [ ] Every workflow and composite action uses a version that runs on Node.js 24, and the .NET installed is still the newest 10.0 release.
- [ ] A `ci.yml` run and a `release.yml` dry run passed with the change, with no Node.js 20 warning, and the dry run's artifacts have the same names and files as those of run 52174401393.

## Notes

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
