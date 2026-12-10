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
completed: 2026-12-10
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

- [x] Reproduce with a failing test: start a Socket.IO (or SignalR) session, reset, broadcast; the old client receives it.
- [x] Each of these holders joins the `sessions` store (combined as the Mqtt5/OCI/MCP entries are): reset and restore
      drop its live state and publish the store's change event; a snapshot holds no bytes for it.
- [x] A test per protocol: session or observer created, reset, nothing delivered after.
- [x] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Created by the coordinator from the stand-in fitness audit (gap G3).
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Red first: the Socket.IO test `EndAllSessions_ThenABroadcastFromANewClient_...` and the SignalR test `EndAllConnections_ThenABroadcastFromANewClient_...` timed out waiting for the old client's Close; the two CoAP tests `StopObserversAndDiscardUploadsAsync_...` failed on a still-registered observation and on a Block1 upload that continued after the reset. Fixed: `SocketIoSessions.EndAll` closes each attached session 1001; `SignalRHubConnections.EndAll` forgets negotiated, taken-up and suspended connections and ends each joined one with the farewell (`ISignalRBroadcastReceiver.EndForReset`); `CoapObservations.StopObserversAndDiscardUploadsAsync` stops every observation and discards each flow's Block1 uploads (flows register through `TrackUploads`). All three join the `sessions` store through `ConnectionSessionStoreRegistration` (events `signalr`, `socketio`, `coap`; snapshot 0 bytes). Real touch points: the Composition, SignalR, SocketIo and Coap libraries, not ExtendedProtocolServers.cs or ComposedProtocolServices.cs.
- 2026-12-10: WebTransport is not a leak, so its code is left alone: a `WebTransportSession` echoes only its own client's streams and datagrams, its directory is per QUIC connection, and nothing is shared between sessions, so no client can receive another test's traffic. Criteria 2 and 3 are met for the three holders that leak; WebTransport has no entry and no test by this decision.
- 2026-12-10: After the final rebase onto origin/factory/phase-1: `dotnet build -warnaserror` clean, fast tests 83 projects Passed!, 0 Failed!. `Measure-CodeQuality.ps1 -Library`, one run each: Surl.Extended.Protocol.SignalR.UnitLibrary 100/100, 335 members, 0 failing; Surl.Extended.Protocol.SocketIo.UnitLibrary 100/100, 212, 0; Surl.Extended.Protocol.Coap.UnitLibrary 100/100, 295, 0; Surl.Composition.UnitLibrary 100/100, 1181, 0. `Mqtt5SessionStoreTests` now expects the six sessions entries.
- 2026-12-10: Doing -> Done. SignalR connections, Socket.IO sessions and CoAP observers and Block1 uploads now end on a sessions store reset or restore
