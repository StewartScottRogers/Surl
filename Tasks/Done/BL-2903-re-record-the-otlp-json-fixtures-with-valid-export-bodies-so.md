---
id: BL-2903
title: Re-record the OTLP JSON fixtures with valid export bodies so their recorded bytes replay whole
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/Fixtures, Conformance/Surl.Conformance.UnitTests/UpstreamCurlExportsTelemetryToSurlTests.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2903 — Re-record the OTLP JSON fixtures with valid export bodies so their recorded bytes replay whole

## Goal

Every OTLP fixture under `Conformance/Surl.Conformance.UnitTests/Fixtures/` holds a request pinned upstream curl 8.21.0 really sent with a valid OTLP body, and the replay tests send those recorded bytes whole, body included.

## Context

BL-2649 (2026-12-12) recorded seven OTLP fixtures with `Record-CurlExchange.ps1`, but the JSON export files it gave curl had a double-brace typo, so the recorded JSON bodies do not decode. Its tests pin only the recorded heads (host and content length replaced) and send their own correct bodies; the fixtures README says so. A fixture is meant to be the exact bytes curl sends, so the replay should be those bytes whole. Re-record with valid bodies, built from the OTLP JSON mapping as BL-2649's tests build them, using only `Record-CurlExchange.ps1` and a build pinned in `UpstreamCurlBuilds.json`; never the Curl port.

## Acceptance criteria

- [x] Each OTLP JSON fixture's recorded body decodes as an OTLP export request, and the README no longer says the bodies are undecodable.
- [x] `UpstreamCurlExportsTelemetryToSurlTests`' replay cases send each fixture's recorded request bytes whole, body included, and still pass with the same answers.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the class's Integration tests pass against pinned curl.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. OTLP JSON, gzip and truncated protobuf fixtures re-recorded from pinned curl 8.21.0 with valid bodies; replays send recorded bytes whole
