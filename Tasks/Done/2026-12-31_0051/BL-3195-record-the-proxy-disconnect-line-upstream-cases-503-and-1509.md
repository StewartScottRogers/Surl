---
id: BL-3195
title: Record the proxy [DISCONNECT] line upstream cases 503 and 1509 expect on linux-x64
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Protocols/Http/Surl.Protocol.HttpProxy.UnitLibrary, Protocols/Http/Surl.Protocol.HttpProxy.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3195 — Record the proxy [DISCONNECT] line upstream cases 503 and 1509 expect on linux-x64

## Goal

Upstream cases 503 and 1509 pass on linux-x64.

## Context

Found by BL-3175 and BL-3178. Evidence: CI run 52884560699 (factory/phase-1, commit 5436e453, artifact upstream-test-case-results-linux-x64; its upstream-test-case-failures.linux-x64.txt holds curl stderr and the server log of each). curl exits 0; the proxy part differs: the case expects a [DISCONNECT] line that the recorded proxy log lacks.

## Acceptance criteria

- [x] A ci.yml run of factory/phase-1 records these cases as pass, and they are added to upstream-test-cases-passing.linux-x64.txt with the pass-rate row moved; or an exclusions row or ADR says why one cannot pass.

## Notes

- 2026-12-31: CI run 52921290418 (commit `686ee12f`) records 503 and 1509 as pass on linux-x64; both are listed and the row moved.

- Cause: upstream runs its proxy as a second `sws`, which reads the same `<servercmd>` file as the origin
  `sws` and, with `connection-monitor`, writes `[DISCONNECT]` to `proxy.input` when the client
  connection is over, after any tunnel (`tests/server/sws.c` at `curl-8_21_0`). The runner gives each
  server half only the commands it implements, and the proxy half implemented only `Testnum`.
- Fix: the proxy half accepts `connection-monitor` and records the line when a connection that sent a
  request ends, not when the server is stopped with the connection still open. `runner.pm` has no
  part in it. Cases 503 and 1509 are the only ones expecting the line in `<proxy>`.
- Needs a ci.yml run of factory/phase-1 to meet the criterion; none dispatched.
- The fix is in `Protocols/Http/Surl.Protocol.HttpProxy.UnitLibrary` and its tests, added to `touches`.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Blocked. Fix landed; needs a ci.yml run of factory/phase-1 to record cases 503 and 1509 passing on linux-x64 and move the pass-rate row
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. Cases 503 and 1509 pass on linux-x64 (CI run 52921290418)
