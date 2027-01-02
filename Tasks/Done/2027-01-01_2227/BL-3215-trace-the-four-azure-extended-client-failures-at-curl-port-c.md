---
id: BL-3215
title: Trace the four Azure extended-client failures at Curl port commit b2557fd
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Documentation/Conformance/CurlPort]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3215 — Trace the four Azure extended-client failures at Curl port commit b2557fd

## Goal

The cause of each of the four failing Azure extended-client tests is known and recorded as a Surl defect or a port finding.

## Context

Found by BL-3207. At port `b2557fd` on win-x64 the port's client fails four `az://` tests that passed at `74f3f45`; see `Documentation/Conformance/CurlPort/Extended.md`, which names them. The specification judges (ADR-0083); the port is never evidence about Surl.

## Acceptance criteria

- [x] Each of the four failures has a recorded cause.
- [x] A Surl defect has its own task; a port defect is an EXT row in `Extended.md` and an entry in `Port-Board-Handoff.md`.

## Notes

- One cause for all four: at `b2557fd` the port reads `az://127.0.0.1/...` as path-style (port ADR-1291), so the tests' URLs are
  stale. No Surl defect and no port defect, so no EXT row or handoff entry. Recorded in `Extended.md`.
- Proved by a temporary, uncommitted edit: path-style URLs and a named account passed all 8 tests of the run.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. All four failures are stale test URLs: the port now reads az:// on an IP address as path-style; follow-up BL-3219.
