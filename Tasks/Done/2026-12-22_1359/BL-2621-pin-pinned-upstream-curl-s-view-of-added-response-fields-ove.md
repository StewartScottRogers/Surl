---
id: BL-2621
title: Pin pinned upstream curl's view of added response fields over HTTP/1.1 and HTTP/2
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2618]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlReadsAddedResponseFieldsFromSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2621 — Pin pinned upstream curl's view of added response fields over HTTP/1.1 and HTTP/2

## Goal

An `Integration` test class proves that pinned upstream curl 8.21.0 receives the fields `--add-header` adds, over HTTP/1.1 and over HTTP/2, and still completes the transfer.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 3.

Oracle: upstream curl. The builds:
- HTTP/1.1: the reference win-x64 build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778);
- HTTP/2: the static 8.21.0 build (ADR-0081).

Their `--help all`, read 2026-12-11, has `-i`, `-D` and `--http2-prior-knowledge`. Measure with `Record-CurlExchange.ps1` first; never use the Curl port. Follow the other `UpstreamCurl...Tests` classes in `Conformance/Surl.Conformance.UnitTests` for locating builds and Inconclusive.

Cases:
- `curl -sS -D headers.txt http://.../a.txt` against `--add-header "*=Cache-Status: surl; hit" --add-header "/a.txt=Repr-Digest: sha-256=:<base64>:"`;
- the same with `--http2-prior-knowledge` against an `h2c`-capable listener;
- a field on a `404` refusal, if ADR-0209 adds fields there.

## Acceptance criteria

- [x] `UpstreamCurlReadsAddedResponseFieldsFromSurlTests` holds the cases, each `[TestCategory("Integration")]`, and each passes with the pinned builds present.
- [x] Each case checks curl's exit code, that curl's `-D` dump holds each added field exactly once, and that the body is the file's bytes.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0209 decided: fields are added to 4xx answers too, so the 404 case is required, not conditional.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Six Integration cases pass against the pinned curl builds (HTTP/1.1 and HTTP/2): served file -D and -i, route, 404
