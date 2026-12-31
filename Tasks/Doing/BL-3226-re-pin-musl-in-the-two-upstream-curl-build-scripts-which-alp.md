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
completed:
---
# BL-3226 — Re-pin musl in the two upstream curl build scripts, which Alpine no longer serves

## Goal

Both build scripts build again from their pins.

## Context

Found by BL-3225 (2026-12-31): `Build-DebugUpstreamCurl.ps1` and `Build-OpenLdapUpstreamCurl.ps1` pin `musl` and `musl-dev` 1.2.5-r13, and Alpine serves only r14, so neither rebuilds once the CI cache is gone. ADR-0104 records the last re-pin. Waiting on Stewart to allow downloading r14.

## Acceptance criteria

- [ ] Both scripts build from a clean cache, the pins match, and a new ADR records the re-pin.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Blocked. Waiting for Stewart to allow downloading musl 1.2.5-r14
- 2026-12-31: Blocked -> Doing.
