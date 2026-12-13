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
completed:
---
# BL-2911 — Make WsHttp2Tests.ShutdownDuringTheSession_EndsItWithNoMoreWritten deterministic

## Goal

`WsHttp2Tests.ShutdownDuringTheSession_EndsItWithNoMoreWritten` passes every run, and a server shutdown during an HTTP/2 WebSocket session behaves the same way every time.

## Context

BL-2780 (`7deca77cc`, 2026-12-12) added WebSocket over HTTP/2 extended CONNECT to `Surl.Protocol.Ws.UnitLibrary`. Its test `ShutdownDuringTheSession_EndsItWithNoMoreWritten` (`Protocols/Http/Surl.Protocol.Ws.UnitTests/WsHttp2Tests.cs`) opens a session, waits until response stream 1 exists, cancels the shutdown token, and asserts the stream did not end on a DATA frame (`EndedOnData` false). BL-2770's lane saw it pass alone but fail 4 of 6 class runs and its in-lock affected-set run, which blocked BL-2770's integration.

So after shutdown the server sometimes still writes an orderly end (DATA with END_STREAM). Decide which is right per BL-2780's rules ("a session given up on is reset CANCEL"; BL-2910 covers CLOSE 1001 on idle timeout), make the production code do that every time if it races, and make the test wait on a deterministic signal, not on timing. A bug fix starts with a test that reproduces it: a loop or a gate that makes the bad interleaving happen on demand.

## Acceptance criteria

- [ ] The cause is written in Notes: a race in the test, in the production shutdown path, or both.
- [ ] If production code raced, it now behaves one way on shutdown, and a test forces the interleaving that used to fail.
- [ ] `WsHttp2Tests` run 30 times in a row with no failure (`dotnet test Protocols/Http/Surl.Protocol.Ws.UnitTests --filter "FullyQualifiedName~WsHttp2Tests"` in a loop); command and result recorded in Notes.
- [ ] `Surl.Protocol.Ws.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-12: Created.
