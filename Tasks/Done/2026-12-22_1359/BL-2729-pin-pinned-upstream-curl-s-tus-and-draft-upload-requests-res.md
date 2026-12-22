---
id: BL-2729
title: Pin pinned upstream curl's tus and draft upload requests, resumed after a dropped PATCH
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2726, BL-2813]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlResumesAnUploadToSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2729 — Pin pinned upstream curl's tus and draft upload requests, resumed after a dropped PATCH

## Goal

An `Integration` test class shows pinned upstream curl 8.21.0 completing each of these against `surl --resumable-uploads`, sending every request by hand:
- a tus upload (`OPTIONS`, `POST`, `HEAD`, `PATCH`);
- a draft interop-6 upload;
- a tus upload whose first `PATCH` a `drop;after-received-bytes` fault cuts, resumed from the `HEAD` offset.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 13.

Oracle: the server is judged by tus 1.0 and the draft revision ADR-0221 names (ADR-0210). The requests are upstream curl's. The reference win-x64 build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778; `--help all` read 2026-12-11) has `-X`, `-H`, `-I` and `--data-binary` but no `--resumable-upload`. Record each request with `Record-CurlExchange.ps1` first. Never use the Curl port.

## Acceptance criteria

- [x] `UpstreamCurlResumesAnUploadToSurlTests` holds the three cases, each `[TestCategory("Integration")]` and passing with the pinned build present.
- [x] Each case checks curl's exit code and status lines, the offsets returned, and the stored file's bytes.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0221 decided: the cutting fault is after-received-bytes (BL-2813); curl 8.21.0 exits 56 expected for a cut request, to be measured here.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Pinned curl 8.21.0 completes a tus upload, a draft interop-6 upload and a tus upload resumed after a cut PATCH (curl exit 56) against surl --resumable-uploads
