---
id: BL-2537
title: Draw non-secret RTSP, Socket.IO and SignalR ids from the seedable identifiers
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2535]
touches: [Protocols/Http/Surl.Protocol.Rtsp.UnitLibrary, Protocols/Http/Surl.Protocol.Rtsp.UnitTests, Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary, Application/Surl.Composition.UnitLibrary/MessageBusStoreRegistration.cs, Application/Surl.Composition.UnitLibrary/ExtendedProtocolServers.cs, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-10
completed:
---
# BL-2537 — Draw non-secret RTSP, Socket.IO and SignalR ids from the seedable identifiers

## Goal

With a random seed set, two runs give the same RTSP session id, Socket.IO sid and SignalR connection id, and the bus
uses the instance's clock; secrets stay cryptographically random.

## Context

From the 2026-12-10 stand-in fitness audit (code reading): RTSP session id from `RandomNumberGenerator.Create()`
(`RtspProtocolServer.cs:124`), Socket.IO sid (`SocketIoSessions.cs:66`), SignalR id helper (`SignalRHubConnections.cs:261`,
use unchecked). `MessageBusStoreRegistration.cs:83` uses `TimeProvider.System` for its in-memory copy. ADR-0124 decision 6
says session and connection tokens are never seeded: decide, per id, whether it is a non-secret identifier (like the S3,
Kafka, AMQP ids already drawn from `IdentifiersForServer`) or a token a peer could guess to hijack a session. The POP3
banner timestamp (`Pop3ProtocolServer.cs:132`) is APOP challenge material: leave it random.

## Acceptance criteria

- [ ] An ADR-0124 amendment states, per id, which side of decision 6 it falls on and why.
- [ ] Each non-secret id is drawn from `IdentifiersForServer(name)` when a seed is set and stays cryptographic otherwise;
      a test shows two same-seed runs give the same ids.
- [ ] The bus's copy path uses the instance's `TimeProvider`; a fake-clock test shows it.
- [ ] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Created by the coordinator from the stand-in fitness audit (gap G8).
- 2026-12-10: Backlog -> Doing.
