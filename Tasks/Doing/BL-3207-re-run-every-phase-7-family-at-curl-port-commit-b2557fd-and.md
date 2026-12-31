---
id: BL-3207
title: Re-run every Phase 7 family at Curl port commit b2557fd and update the findings files
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Documentation/Conformance/CurlPort]
requirement: none
created: 2026-12-31
completed:
---
# BL-3207 — Re-run every Phase 7 family at Curl port commit b2557fd and update the findings files

## Goal

Every file in `Documentation/Conformance/CurlPort` states what the pinned port commit `b2557fd` does beside pinned upstream curl.

## Context

Found by BL-3205. `CurlPortBuilds.json` pins the port at `b2557fd`, but the findings files and their README sums were measured at `74f3f45`; ADR-0089 decision 10 asks for every family to be re-run when the pin moves. BL-3205 re-ran the SCP and SFTP family on Windows only and added SSH-4 and SSH-5. Start at `Conformance/Surl.Conformance.CurlPort.UnitTests` and `Documentation/Conformance/CurlPort/README.md`. Upstream curl 8.21.0 is the oracle; the port never is.

## Acceptance criteria

- [ ] Every family's Phase 7 tests have been run at `b2557fd` on Windows, and on linux-x64 and osx-arm64 by `curl-port-phase-7`; each unlisted difference is a findings row and each listed one that no longer shows is removed.
- [ ] The README's pins and sums say which port commit they were measured at, truthfully.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
