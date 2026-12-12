---
id: BL-2640
title: Pin pinned upstream curl's discovery, code, device and refresh requests against surl's provider
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2637, BL-2830, BL-2631]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlRunsOpenIdConnectFlowsAgainstSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2640 — Pin pinned upstream curl's discovery, code, device and refresh requests against surl's provider

## Goal

An `Integration` test class shows pinned upstream curl 8.21.0, driven with generic options, completing each OpenID Connect exchange against `surl`:
- a discovery `GET`;
- a JWKS `GET`;
- an authorize request (`-D -` to read the `302`);
- the code exchange with a verifier;
- a device authorization and its token poll after the test approves;
- a refresh.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 24.

Oracle: the provider's answers are judged by the RFCs (ADR-0210, ADR-0211). The requests are upstream curl's. The reference win-x64 build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778; `--help all` read 2026-12-11) has `-d`, `-u`, `-D` and `--oauth2-bearer`. Record with `Record-CurlExchange.ps1` first. Never use the Curl port: this is an original `https` server.

## Acceptance criteria

- [x] `UpstreamCurlRunsOpenIdConnectFlowsAgainstSurlTests` holds one `[TestCategory("Integration")]` case per exchange above, each passing with the pinned build present.
- [x] Each case checks curl's exit code and the RFC members of the answer. The token cases check the recorded request bytes, committed as fixtures beside the test.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: upstream curl only, with generic options (`-d`, `-D -`, `--oauth2-bearer`); the authorize case sends the user with `-u`; the device approval is a store operation run through the control endpoint; no Curl port client.
- 2026-12-11: task-planner: depends on BL-2830, which composes the device authorization endpoint this task's device flow needs.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Pinned upstream curl 8.21.0 completes discovery, JWKS, authorize, code exchange, device poll and refresh against surl; 10 Integration cases pass, request bytes fixtured.
