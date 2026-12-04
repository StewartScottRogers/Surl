---
id: BL-2391
title: Test that the SignalR 101 upgrade answer carries no Sec-WebSocket-Protocol
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: []
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2391 — Test that the SignalR 101 upgrade answer carries no Sec-WebSocket-Protocol

## Goal

A SignalR unit test asserts that the `101` answer to a WebSocket upgrade carries no `Sec-WebSocket-Protocol` field.

## Context

Found by BL-2383. Row `SignalR:RFC6455-4.2-1` in `Documentation/Conformance/Extended/SignalR.md` (ADR-0071, ADR-0084 decision 2) requires that no subprotocol is chosen. `SignalRRequestAnswerer.Upgrade` writes its own `101` fields and never sets that field, but only `WebSocketUpgradeAcceptanceTests.Accept_NoServerSubprotocol_WritesThe101WithoutSecWebSocketProtocol` in `Surl.WebSocket.UnitTests` checks the behaviour, and the SignalR answerer does not call it. Add a test in `Surl.Extended.Protocol.SignalR.UnitTests` (`SignalRRequestAnswererTests`) that sends an upgrade offering `Sec-WebSocket-Protocol` and checks the answer has none, then replace the UNCOVERED mark in the matrix row with its name.

## Acceptance criteria

- [x] A `SignalRRequestAnswererTests` test upgrades with `Sec-WebSocket-Protocol` offered and asserts the `101` has no such field.
- [x] The `SignalR:RFC6455-4.2-1` row names that test and no longer says UNCOVERED.

## Notes

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing.
- 2026-12-04: Doing -> Done. SignalR 101 no-subprotocol test added and named in the RFC6455-4.2-1 row
