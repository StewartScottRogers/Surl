---
id: BL-2656
title: Pin pinned upstream curl's PROPFIND requests against surl --webdav
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2653]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlListsAWebDavFolderOnSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2656 — Pin pinned upstream curl's PROPFIND requests against surl --webdav

## Goal

An `Integration` test class shows pinned upstream curl 8.21.0 sending `PROPFIND` with `Depth: 0` and `Depth: 1`, with an empty body and with an `allprop` body, to `surl --webdav`, and getting `207` multistatus bodies that list the folder as RFC 4918 section 9.1 says.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 14.

Oracle: the answers are judged by RFC 4918 (ADR-0210, ADR-0213). The requests are upstream curl's. The reference win-x64 build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778; `--help all` read 2026-12-11) has `-X`, `-H` and `--data`. Record each request with `Record-CurlExchange.ps1` first. Never use the Curl port: `http` is an original scheme.

## Acceptance criteria

- [x] `UpstreamCurlListsAWebDavFolderOnSurlTests` holds the four cases, each `[TestCategory("Integration")]` and passing with the pinned build present.
- [x] Each case checks curl's exit code (0), the `207`, and the `href` and `resourcetype` of each listed member, with the recorded request bytes committed as fixtures.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.
- [x] Two more cases: `PROPFIND` with no `Depth` gives `403` with `propfind-finite-depth`, and `-X OPTIONS` shows `DAV` and `Allow`.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0213 (BL-2650) decided; two cases are added to the four: no Depth field (403, propfind-finite-depth) and OPTIONS (DAV and Allow).
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. upstream curl's PROPFIND (Depth 0/1, empty and allprop body), no-Depth PROPFIND and OPTIONS pinned against surl --webdav
