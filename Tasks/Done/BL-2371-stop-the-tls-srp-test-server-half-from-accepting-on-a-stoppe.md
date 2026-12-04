---
id: BL-2371
title: Stop the TLS-SRP test server half from accepting on a stopped listener when it is disposed
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2371 — Stop the TLS-SRP test server half from accepting on a stopped listener when it is disposed

## Goal

Disposing `UpstreamTestCaseTlsSrpServerHalf` never throws, whatever state its listener is in, so `RunAsync_EveryCaseWithAComposedServerHalf_WritesOneResultLinePerCase` no longer fails on it.

## Context

On 2026-12-04, PR #175 (commit a4505380f) failed the Release workflow's "Conformance against the published osx-arm64" job, run 47411682076 or 47411681830, attempt 1. 1 test failed and 1,690 passed:

```
Failed RunAsync_EveryCaseWithAComposedServerHalf_WritesOneResultLinePerCase [1 m 34 s]
System.InvalidOperationException: Not listening. You must call the Start() method before calling this method.
  at UpstreamTestCaseTlsSrpServerHalf.AcceptAsync(TcpListener listener, CancellationToken) in UpstreamTestCaseTlsSrpServerHalf.cs
  at UpstreamTestCaseTlsSrpServerHalf.DisposeAsync() in UpstreamTestCaseTlsSrpServerHalf.cs:line 78
  at UpstreamTestCasesAgainstSurlTests.CaseRun.RunSelectedCaseOnceAsync(..., CaseAttempt attempt, ...)
  at UpstreamTestCasesAgainstSurlTests.CaseRun.RunSelectedCaseAsync(...)
```

`DisposeAsync` awaits an accept on a `TcpListener` that has already stopped, or was never started. `RunSelectedCaseOnceAsync` and `CaseAttempt` came with BL-2366 (commit ef451595a), which replays a case once on libssh2's `-8` key-exchange failure. Check whether that retry path starts or disposes a server half twice, or disposes one it never started. Then make disposal safe: an accept loop that ends cleanly on a stopped listener, and disposal that is safe to call twice.

## Acceptance criteria

- [x] Notes state the cause: which path stopped the listener before `DisposeAsync`'s accept.
- [x] A fast test reproduces it (disposing a server half whose listener is stopped, or disposing one twice) and passes with the fix.
- [x] The whole-solution build is clean and the fast tests are green.

## Notes

Cause: the accept loop re-enters AcceptTcpClientAsync after a connection while DisposeAsync has already called TcpListener.Stop(), which throws InvalidOperationException ("Not listening"). The catch filter did not name it, so it escaped through Task.WhenAll in DisposeAsync. BL-2366's retry path is not involved: each attempt owns its own `await using` server half. Fix: the filter also ends on InvalidOperationException, and DisposeAsync is idempotent (a second call used to hit the disposed CancellationTokenSource). Tests: UpstreamTestCaseTlsSrpServerHalfTests.

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-04: Doing -> Done. TLS-SRP server half disposes safely on a stopped listener and when disposed twice
