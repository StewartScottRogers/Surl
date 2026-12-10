---
id: BL-2535
title: Clear SignalR, Socket.IO, CoAP and WebTransport session state on store reset
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary/ExtendedProtocolServers.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitTests, Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.Coap.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary]
requirement: FR-061
created: 2026-12-10
completed:
---
# BL-2535 — Clear SignalR, Socket.IO, CoAP and WebTransport session state on store reset

## Goal

Resetting or restoring the `sessions` store between tests drops every live SignalR connection, Socket.IO session, CoAP
observation and block-wise upload, and WebTransport session, so one test's clients never receive another test's traffic.

## Context

From the 2026-12-10 stand-in fitness audit (code reading): `ExtendedProtocolServers.cs:180, 182-183` build a fresh
`SignalRHubConnections` and `SocketIoSessions` that no store sees; `ComposedProtocolServices.cs:118` holds
`CoapObservations`, and `CoapBlock1Uploads` is the same; WebTransport sessions are unregistered too. The `sessions` store
joins only Mqtt5, OCI tokens and MCP (`SurlServerComposition.Start.cs:660-670`). Project folders above are guesses;
find the real ones.

## Acceptance criteria

- [ ] Reproduce with a failing test: start a Socket.IO (or SignalR) session, reset, broadcast; the old client receives it.
- [ ] Each of these holders joins the `sessions` store (combined as the Mqtt5/OCI/MCP entries are): reset and restore
      drop its live state and publish the store's change event; a snapshot holds no bytes for it.
- [ ] A test per protocol: session or observer created, reset, nothing delivered after.
- [ ] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Created by the coordinator from the stand-in fitness audit (gap G3).
- 2026-12-10: Backlog -> Doing.
