---
id: BL-2744
title: Pin pinned upstream curl's DPoP requests, with a proof computed in the test, against surl --dpop-required
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2741]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlSendsDpopProofsToSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2744 — Pin pinned upstream curl's DPoP requests, with a proof computed in the test, against surl --dpop-required

## Goal

An `Integration` test class shows pinned upstream curl 8.21.0 against `surl --dpop-required` in three cases:
- `--oauth2-bearer t0ken` is refused `401` with `invalid_token`;
- `-H "Authorization: DPoP t0ken" -H "DPoP: <proof>"` with a proof built in C# for that request is served `200`;
- the same proof sent again is refused with `invalid_dpop_proof`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 17.

Oracle: the server is judged by RFC 9449 (ADR-0210, ADR-0223). The requests are upstream curl's. The reference win-x64 build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778; `--help all` read 2026-12-11) has `--oauth2-bearer` and `-H` but no `--dpop`. Record each request with `Record-CurlExchange.ps1` first, so the proof's `htu` matches the URL curl sends. Never use the Curl port.

## Acceptance criteria

- [x] `UpstreamCurlSendsDpopProofsToSurlTests` holds the three cases, each `[TestCategory("Integration")]` and passing with the pinned build present.
- [x] Each case checks curl's exit code, the status, and the `WWW-Authenticate` value byte for byte where there is one.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. UpstreamCurlSendsDpopProofsToSurlTests: 9 Integration tests pass against pinned curl 8.21.0
