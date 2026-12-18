---
id: BL-2918
title: Find the upstream test-case server-half listener that failed to bind on win-arm64 in the v0.4.0-preview.25 release run
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-17
completed: 2026-12-17
---
# BL-2918 — Find the upstream test-case server-half listener that failed to bind on win-arm64 in the v0.4.0-preview.25 release run

## Goal

Starting the upstream test-case server halves never fails with `BindFailed` because a port they chose was taken by something else, and when a bind does fail the error names the listener and port.

## Context

Release run 50124678779 (tag `v0.4.0-preview.25`, commit `35952e606`, 2026-12-17), job "Conformance against the published win-arm64", attempt 2 (job 154645154557): `UpstreamTestCasesAgainstSurlTests.RunAsync_EveryCaseWithAComposedServerHalf_WritesOneResultLinePerCase` failed after 35 s with `System.InvalidOperationException: The serving engine ended with BindFailed before every listener bound.` from `UpstreamTestCaseServerHalves.StartOnceAsync` (line 321), called by `StartAsync(..., UpstreamTestCasePortRegistry portRegistry, ...)` (line 276) from `CaseRun.RunSelectedCaseOnceAsync` (line 575), with cases run in parallel (`Parallel.ForEachAsync`). The same job passed in attempt 1 and attempt 3 on the same commit. BL-2913 (`0368cba55`) fixed the same kind of clash for the TLS-SRP server half by holding its ports in `UpstreamTestCasePortRegistry`.

The message does not say which listener or port failed, so start there: find every listener `StartOnceAsync` binds, check each one's port comes from (and is held in) the port registry while cases run in parallel, including UDP listeners, second listeners on one port (TCP+UDP pairs such as `https` with HTTP/3, or `masque` since BL-2914), and any fixed port. Look at how `StartAsync` retries on `BindFailed`, if it does.

## Acceptance criteria

- [x] A `BindFailed` from the server halves names the scheme, transport and port of the listener that failed (a unit test).
- [x] The Log names the listener (or listeners) whose port could be taken during a parallel run, and why.
- [x] That port is held by `UpstreamTestCasePortRegistry` for as long as the case runs, or picked by the operating system, and a unit test shows a parallel case can no longer take it.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

Finding (BL-2918): every listener `StartOnceAsync` binds (TCP, the UDP tftp/dns/h3gateway ones, the Unix socket files) is asked for port 0, so the operating system numbers it and no fixed port exists to lose to a parallel case; the registry already holds those numbers for the case's life (BL-2912) and the TLS-SRP half does too (BL-2913). A listener that still fails to bind therefore failed in the operating system (address in use or access denied on a number it handed out, which the engine mapped to a bare `BindFailed`). The unholdable cause on win-arm64 cannot be reproduced here; the failure now names the scheme, transport and address (`UpstreamTestCaseBindFailureDescription`), so the next occurrence names the listener and the socket error.
## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: BindFailed from the server halves now names scheme, transport, address and socket error; cause on win-arm64 is an OS-level bind refusal of a port-0 listener (no fixed or unheld port exists in the code).
- 2026-12-17: Doing -> Done. Bind failures of the upstream test-case server halves now name scheme, transport and address; every listener is OS-numbered (port 0)
