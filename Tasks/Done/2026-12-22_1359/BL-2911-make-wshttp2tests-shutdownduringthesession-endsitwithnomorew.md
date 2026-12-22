---
id: BL-2911
title: Make WsHttp2Tests.ShutdownDuringTheSession_EndsItWithNoMoreWritten deterministic
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Ws.UnitTests/WsHttp2Tests.cs, Protocols/Http/Surl.Protocol.Ws.UnitLibrary]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2911 — Make WsHttp2Tests.ShutdownDuringTheSession_EndsItWithNoMoreWritten deterministic

## Goal

`WsHttp2Tests.ShutdownDuringTheSession_EndsItWithNoMoreWritten` passes every run, and a server shutdown during an HTTP/2 WebSocket session behaves the same way every time.

## Context

BL-2780 (`7deca77cc`, 2026-12-12) added WebSocket over HTTP/2 extended CONNECT to `Surl.Protocol.Ws.UnitLibrary`. Its test `ShutdownDuringTheSession_EndsItWithNoMoreWritten` (`Protocols/Http/Surl.Protocol.Ws.UnitTests/WsHttp2Tests.cs`) opens a session, waits until response stream 1 exists, cancels the shutdown token, and asserts the stream did not end on a DATA frame (`EndedOnData` false). BL-2770's lane saw it pass alone but fail 4 of 6 class runs and its in-lock affected-set run, which blocked BL-2770's integration.

So after shutdown the server sometimes still writes an orderly end (DATA with END_STREAM). Decide which is right per BL-2780's rules ("a session given up on is reset CANCEL"; BL-2910 covers CLOSE 1001 on idle timeout), make the production code do that every time if it races, and make the test wait on a deterministic signal, not on timing. A bug fix starts with a test that reproduces it: a loop or a gate that makes the bad interleaving happen on demand.

## Acceptance criteria

- [x] The cause is written in Notes: a race in the test, in the production shutdown path, or both.
- [x] If production code raced, it now behaves one way on shutdown, and a test forces the interleaving that used to fail.
- [x] `WsHttp2Tests` run 30 times in a row with no failure (`dotnet test Protocols/Http/Surl.Protocol.Ws.UnitTests --filter "FullyQualifiedName~WsHttp2Tests"` in a loop); command and result recorded in Notes.
- [x] `Surl.Protocol.Ws.UnitLibrary` stays at 100% line and branch coverage.

## Notes

Cause: a race in the test, not in production. The test cancelled only the exchange's `CancellationToken` and left `ShutdownToken` unset, so `ExchangeContext.IsCancelledForALimit` was true: the server read it as an idle timeout or maximum duration and tried its `CLOSE` 1001 farewell with `END_STREAM` (ADR-0059), which sometimes reached the stream before the connection was cut off and sometimes did not. A real shutdown sets `ShutdownToken` too; the server then lets `OperationCanceledException` escape and writes nothing more, which is what the test asserts and what `ExchangeCancelledAtShutdown_EndsWithNoClose` does for HTTP/1.1. Fix: the test sets `ShutdownToken` to the shutdown token and expects the `OperationCanceledException` from `ServeAsync`. Production code did not race, so no production change and no interleaving test is needed (the limit case is BL-2910's).

30 runs: `for i in 1..30: dotnet test Protocols/Http/Surl.Protocol.Ws.UnitTests --filter FullyQualifiedName~WsHttp2Tests` - 30 x `Passed! 41`, 0 failed (before the fix every run failed with the `OperationCanceledException` once `ShutdownToken` was set, and the original showed the flake). Library coverage measured by Measure-CodeQuality.ps1 for Surl.Protocol.Ws.UnitLibrary: line 100, branch 100.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. The HTTP/2 shutdown test now models a real shutdown (ShutdownToken set); the race was in the test
