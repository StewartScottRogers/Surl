---
id: BL-3164
title: Keep pushes to the audit branch from starting CI and Gource runs
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3159]
touches: [.github/workflows/ci.yml, .github/workflows/gource.yml]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3164 — Keep pushes to the audit branch from starting CI and Gource runs

## Goal

A push to the `audit` branch starts no workflow run.

## Context

ADR-0243 decision 1. The Audit tab commits each of Stewart's moves to `audit`, and GitHub reads a push's workflows from the
pushed commit, so this must be on `factory/phase-1` before BL-3163 creates the branch from it. Today `ci.yml`
ignores `gource` and `factory/**`, and `gource.yml` ignores `gource` and `board`.

## Acceptance criteria

- [x] The `push` trigger of `ci.yml` and of `gource.yml` ignores the branch `audit`, and their other triggers are unchanged.
- [x] Both files parse as YAML, and their header comments stay true.

## Notes

- Parsed with YamlDotNet from the local NuGet cache (nothing added to the solution). The other workflows have no
  branch `push` trigger.
- `gource.yml`'s `decide` job still counts `audit` commits as new commits, so a later hourly or other run may render
  for them. The header says so.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. A push to the audit branch starts neither the CI nor the Gource workflow
