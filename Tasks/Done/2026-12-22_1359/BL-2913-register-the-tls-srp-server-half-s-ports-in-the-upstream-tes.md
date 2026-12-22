---
id: BL-2913
title: Register the TLS-SRP server half's ports in the upstream test-case port registry
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2913 — Register the TLS-SRP server half's ports in the upstream test-case port registry

## Goal

No two upstream test cases running side by side can share a TLS-SRP server half's port, as BL-2912 already guarantees for every other server half.

## Context

BL-2912 (`54bc2d4f9`, 2026-12-12) found that cases running in parallel each bind on port 0. One case's `localhost` URL could therefore reach another case's listener, as test798 reached test673's. The fix was `UpstreamTestCasePortRegistry`, one per run: `UpstreamTestCaseServerHalves.StartAsync` redraws until its ports are free of every other live case's. `Conformance/Surl.Conformance.UpstreamTestCases.UnitTests/UpstreamTestCaseTlsSrpServerHalf.cs` binds its own ephemeral ports outside that path, so its ports are not registered and the same cross-case reuse is still possible.

## Acceptance criteria

- [x] The TLS-SRP server half's ports are taken through `UpstreamTestCasePortRegistry` and released when it is disposed.
- [x] A deterministic test shows a TLS-SRP half redrawing a port another live case holds.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

UpstreamTestCaseTlsSrpServerHalf.Start now takes the run's UpstreamTestCasePortRegistry, redraws (at most 20 draws, as BL-2912) until neither port is held by another live case or this case's other halves, and releases them on dispose. The whole-run upstream test (Windows, pinned curl) passed.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. The TLS-SRP server half now holds its ports in the upstream test-case port registry and redraws past other live cases' ports
