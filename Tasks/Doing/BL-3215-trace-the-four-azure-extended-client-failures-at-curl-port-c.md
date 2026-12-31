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
completed:
---
# BL-3215 — Trace the four Azure extended-client failures at Curl port commit b2557fd

## Goal

The cause of each of the four failing Azure extended-client tests is known and recorded as a Surl defect or a port finding.

## Context

Found by BL-3207. At port `b2557fd` on win-x64 the port's client fails four `az://` tests that passed at `74f3f45`; see `Documentation/Conformance/CurlPort/Extended.md`, which names them. The specification judges (ADR-0083); the port is never evidence about Surl.

## Acceptance criteria

- [ ] Each of the four failures has a recorded cause.
- [ ] A Surl defect has its own task; a port defect is an EXT row in `Extended.md` and an entry in `Port-Board-Handoff.md`.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
