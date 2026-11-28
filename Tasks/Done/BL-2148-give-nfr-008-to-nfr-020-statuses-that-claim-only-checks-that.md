---
id: BL-2148
title: Give NFR-008 to NFR-020 statuses that claim only checks that exist
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Product/Requirements.md]
requirement: none
created: 2026-11-28
completed: 2026-11-28
---
# BL-2148 — Give NFR-008 to NFR-020 statuses that claim only checks that exist

## Goal

Each of NFR-008 to NFR-020 in `Documentation/Product/Requirements.md` has a status the non-functional section's preamble allows: `Enforced by` an existing gate, or `Draft` with what it waits on in brackets.

## Context

Split from BL-2120 (2026-11-28), whose run timed out. NFR-008 to NFR-020 say `Draft` with no bracketed reason. BL-2120's run wrote all thirteen rows, saved in the stash named `darkfactory BL-2120 20261128-060304`; find its index N with `git stash list` (match the message, not the number). Read them with `git show "stash@{N}:Documentation/Product/Requirements.md"` and copy rows NFR-008 to NFR-020 in with the Edit tool, then update `Last updated:` to the day you finish. Do not `git apply` the whole file: NFR-007's row and the `CodeMetricsConfig.txt` comment belong to the sibling task, which may have landed first.

The stash's statuses: NFR-013, NFR-018 and NFR-020 `Enforced by` the `ci.yml` fast-test job; the rest `Draft` with what each waits on. Before keeping a row, check every test class and type it names exists (`Grep` for `ConnectionLimitsTests`, `ExchangeLimitsTests`, `RequestHeadLimitTests`, `RtspRefusalTests`, `ServerTlsSettingsTests`, `TlsSrpStreamTests`, `VerboseLogEscapingTests`, `ExchangeLogEscapingTests`, `ComposedServing`, `ServingEngine.RefuseAsync` and the others), and that each `Enforced by` row's tests do hold the default, the option and 0. ADR-0006 sections 1 to 5 are the source of the targets. The follow-up tasks for what the `Draft` rows wait on are already filed (the `--max-line`/`--max-message`/`--max-filesize` 0 fixes, the head-timeout decision, the refusal write deadline fixes, the `ComposedServing` test, the banner-version decision); several depend on this one. Lanes may not run git checkout or git stash. Stand-in: nothing to add; documentation only.

## Acceptance criteria

- [x] Each of NFR-008 to NFR-020 has a status that the section preamble allows: `Enforced by` an existing gate, or `Draft` with what it waits on in brackets.

## Notes

- 2026-11-28: The stash was not read: `git stash list` was denied by the run's permissions, so no other route
  to the stash was tried. The thirteen statuses were written from ADR-0006 sections 1 to 5 (amendment 3 included),
  the tests in the tree and the filed follow-up tasks. `Draft` and `Enforced by` fall on the rows Context names.
- NFR-013, NFR-018 and NFR-020 are `Enforced by` the `ci.yml` fast-test job. NFR-013's default and 0 for RTSP are
  held through what it shares with HTTP (`ExchangeLimitsTests`, `HttpConnectionReaderTests`); the row says so.
- NFR-014 to NFR-016 wait on BL-2157 only: BL-2149 to BL-2156 are Done in this tree, but no one has yet checked
  every use of the three limits against 0, so the rows claim nothing about them.
- Delivered in the lane's session rather than by an `align-and-document` subagent: one table in one file.
  `dotnet build` clean (0 warnings) and every fast-test project passed. No `.cs` or project file changed.

## Log

- 2026-11-28: Created.
- 2026-11-28: Renumbered from BL-2126 to BL-2148; an archived task holds BL-2126.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. NFR-008 to NFR-020 state Enforced by existing fast tests (013, 018, 020) or Draft with what each waits on
