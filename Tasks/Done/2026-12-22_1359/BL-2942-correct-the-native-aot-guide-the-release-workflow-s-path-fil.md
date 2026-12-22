---
id: BL-2942
title: Correct the Native AOT guide, the release workflow's path filter and ADR-0229 where they disagree with the scripts
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Wiki/Native-AOT-And-Debugging.md, .github/workflows/release.yml, Documentation/Planning/Decisions/ADR-0229-managed-and-native-debugging-and-native-aot-consumption-gate-every-release.md, Documentation/Product/Requirements.md]
requirement: NFR-021
created: 2026-12-17
completed: 2026-12-17
---
# BL-2942 — Correct the Native AOT guide, the release workflow's path filter and ADR-0229 where they disagree with the scripts

## Goal

The Native AOT guide, `release.yml`'s path filter and ADR-0229 match the scripts and files they describe, and unproven steps are stated as present-tense facts, not task links.

## Context

Verified 2026-12-17:
- `Documentation/Wiki/Native-AOT-And-Debugging.md` ~line 126 says `Test-AotConsumer.ps1` without `-RequireDebugger` "ends exit 2" when no debugger is installed. `Test-AotConsumer.ps1` (lines 243-283) prints "skipped" and exits 0; only `Test-NativeDebugSession.ps1` exits 2.
- `.github/workflows/release.yml` `pull_request.paths` (lines ~58-77) lacks `Test-NativeDebugSession.ps1`, which `Test-AotConsumer.ps1` runs as step 7.
- `ADR-0229` Consequences (~line 139) says NFR-021 is `Draft`; it is Enforced (Requirements.md). Decision 2 omits the empty `Directory.Build.targets` beside the empty `Directory.Build.props` in `Application/Surl.Api.AotConsumer`. Extend Amendment 1 (line ~147).
- The wiki's "Not yet proved" and "Last manual debugging walk-through" sections and the table rows link `Tasks/...` and BL numbers (also lines ~69, 82, 159-164), and NFR-021's row in `Requirements.md` ends "(BL-2934 Log) ... BL-2937". Rewrite as facts about the release job: which steps (nuget.org push of `.snupkg` files, the `Checksums` step with them, `-FetchOne`) have run in no workflow yet; interactive stepping has had no manual walk-through. Keep that honesty. BL-2937 stays assigned to Stewart; one link to it may remain in the walk-through section only if the recording place needs it.

## Acceptance criteria

- [x] The guide's `Test-AotConsumer.ps1` sentence says exit 0 with "skipped" and that only `Test-NativeDebugSession.ps1` exits 2; `-RequireDebugger` turns a skip into a failure.
- [x] `release.yml` lists `Test-NativeDebugSession.ps1` under `pull_request.paths`; the file still parses as YAML (checked by reading, no workflow is dispatched).
- [x] ADR-0229 says NFR-021 is Enforced and names `Directory.Build.targets` in the consumer; Amendment 1 carries both.
- [x] The guide and NFR-021's row contain no `Tasks/` link and no "BL-" tracking in "Not yet proved" and the table, yet still name every unproven step.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Doing -> Done. Guide, release.yml path filter, ADR-0229 and NFR-021 row corrected
