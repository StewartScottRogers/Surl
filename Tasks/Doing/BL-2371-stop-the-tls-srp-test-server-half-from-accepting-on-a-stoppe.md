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
completed:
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

- [ ] Notes state the cause: which path stopped the listener before `DisposeAsync`'s accept.
- [ ] A fast test reproduces it (disposing a server half whose listener is stopped, or disposing one twice) and passes with the fix.
- [ ] The whole-solution build is clean and the fast tests are green.

## Notes

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
