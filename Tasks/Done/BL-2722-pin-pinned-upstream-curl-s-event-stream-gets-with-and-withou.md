---
id: BL-2722
title: Pin pinned upstream curl's event-stream GETs with and without Last-Event-ID against surl --sse
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2718]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlReadsAnEventStreamFromSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2722 — Pin pinned upstream curl's event-stream GETs with and without Last-Event-ID against surl --sse

## Goal

An `Integration` test class shows pinned upstream curl 8.21.0 reading `surl --sse` streams:
- `curl -N` reads the whole stream;
- `curl -N -H "Last-Event-ID: 1"` reads only the events after `1`;
- a `GET` after the stream is used up gets `204`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 12.

Oracle: the stream is judged by WHATWG HTML section 9.2 (ADR-0210, ADR-0220). The requests are upstream curl's. The reference win-x64 build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778; `--help all` read 2026-12-11) has `-N` and `-H` but no `--sse`. Record each request with `Record-CurlExchange.ps1` first. Never use the Curl port.

## Acceptance criteria

- [x] `UpstreamCurlReadsAnEventStreamFromSurlTests` holds the three cases, each `[TestCategory("Integration")]` and passing with the pinned build present.
- [x] Each case also checks the request bytes against the 2026-12-11 measurement in ADR-0220 (`GET`, `Host`, `User-Agent: curl/8.21.0`, `Accept: */*`, and for a resume exactly one more line `Last-Event-ID: <id>`).
- [x] Each case checks curl's exit code, the status and content type, and the body text byte for byte against the event file.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0220 decided: request bytes for -N and -H "Last-Event-ID: 2" were measured 2026-12-11 and are in the ADR; the case checks them.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Three Integration cases pass against pinned curl 8.21.0 and surl --sse
