---
id: BL-3226
title: Re-pin musl in the two upstream curl build scripts, which Alpine no longer serves
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Build-DebugUpstreamCurl.ps1, Build-OpenLdapUpstreamCurl.ps1, UpstreamCurlBuilds.json, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3226 — Re-pin musl in the two upstream curl build scripts, which Alpine no longer serves

## Goal

Both build scripts build again from their pins.

## Context

Found by BL-3225 (2026-12-31): `Build-DebugUpstreamCurl.ps1` and `Build-OpenLdapUpstreamCurl.ps1` pin `musl` and `musl-dev` 1.2.5-r13, and Alpine serves only r14, so neither rebuilds once the CI cache is gone. ADR-0104 records the last re-pin. Waiting on Stewart to allow downloading r14.

## Acceptance criteria

- [x] Both scripts build from a clean cache, the pins match, and a new ADR records the re-pin.

## Notes

Built 2026-12-31 on Docker Desktop, each build twice from a clean container: the same hashes both times (ADR-0255).
Only musl had moved; every other Alpine pin installed. `curl -V` of both curls is unchanged. CI has not yet built them.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Blocked. Waiting for Stewart to allow downloading musl 1.2.5-r14
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. both build scripts pin musl 1.2.5-r14 and build again; new pins recorded in ADR-0255
