---
id: BL-2777
title: Pin pinned upstream curl's client hint requests against surl --vary
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2774]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlSendsClientHintsToSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2777 — Pin pinned upstream curl's client hint requests against surl --vary

## Goal

An `Integration` test class shows pinned upstream curl 8.21.0 against `surl --accept-ch --critical-ch --vary`:
- a plain `GET` gets the fallback file and `Accept-CH`;
- a `GET` with `-H "Sec-CH-UA-Mobile: ?1"` gets the mobile file and `Vary: Sec-CH-UA-Mobile`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 22.

Oracle: upstream curl and RFC 8942 (ADR-0226; `Critical-CH` is the expired draft `draft-davidben-http-client-hint-reliability-02`, not RFC 8942). The reference win-x64 build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778; `--help all` read 2026-12-11) has no client-hint option and sends hints with `-H`. Record each request with `Record-CurlExchange.ps1` first. Never use the Curl port.

## Acceptance criteria

- [x] `UpstreamCurlSendsClientHintsToSurlTests` holds both cases, each `[TestCategory("Integration")]` and passing with the pinned build present.
- [x] A third case with `--critical-ch` shows `Critical-CH` on the answer, and that curl neither retries nor changes its exit code.
- [x] Each case checks curl's exit code, the `Accept-CH` and `Vary` fields, and the body bytes.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Amended by BL-2772 (ADR-0226): Critical-CH case added.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. pinned curl 8.21.0 client-hint requests (plain, -H Sec-CH-UA-Mobile ?1, Critical-CH no retry) verified against surl --accept-ch/--critical-ch/--vary
