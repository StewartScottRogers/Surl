---
id: BL-2304
title: Decide and test what the Socket.IO open packet advertises as maxPayload when --max-message is 0
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitTests, Documentation/Planning/Decisions/ADR-0120-socket-io-server-protocol.md]
requirement: NFR-015
created: 2026-12-02
completed: 2026-12-02
---
# BL-2304 — Decide and test what the Socket.IO open packet advertises as maxPayload when --max-message is 0

## Goal

With `--max-message 0` the Socket.IO server's Engine.IO open packet says what "no limit" means to a client, and a test holds it.

## Context

Found by BL-2157's audit (2026-12-02). `SocketIoSession.OpenPacket` passes `context.Limits.MaxMessageBytes` to `EngineIoOpenPacket.Write`, so at 0 the packet carries `"maxPayload":0`. Every enforcing site (`SocketIoPollingAnswerer`, `SocketIoWebSocketTransport`, `SocketIoPendingBinaryPacket`) already treats 0 as no limit, but ADR-0120 line 163 says only that `maxPayload` is `--max-message`, and no test asserts the open packet at 0. Decide (omit the field, or write the largest value) by what Engine.IO clients do with 0, record it in ADR-0120 as "Decided by Claude under Stewart's delegation", and apply it. Stand-in: a test that turns the limit off connects a Socket.IO client and must not see a payload cap of 0.

## Acceptance criteria

- [x] ADR-0120 states what the open packet carries when `--max-message` is 0.
- [x] A test in `SocketIoSessionTests` asserts the open packet at `maxMessageBytes: 0`.
- [x] The existing tests for a non-zero limit still pass and `dotnet build` is clean.

## Notes

Decided: maxPayload is 2147483647 at --max-message 0 (ADR-0120 amendment 3). Existing test pinned 0; renamed and updated.

## Log

- 2026-12-02: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. maxPayload advertised as 2147483647 at --max-message 0; ADR-0120 amendment 3; test updated
