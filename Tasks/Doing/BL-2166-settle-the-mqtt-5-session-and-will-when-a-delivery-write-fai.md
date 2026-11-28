---
id: BL-2166
title: Settle the MQTT 5 session and Will when a delivery write fails
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests]
requirement: none
created: 2026-11-28
completed:
---
# BL-2166 — Settle the MQTT 5 session and Will when a delivery write fails

## Goal

An `mqtt5` connection whose delivery of a `PUBLISH` throws (an `IOException` from a reset peer) still
closes its session, settles its Will and ends its client registration.

## Context

Found while working BL-2142 (2026-11-28), by reading the code; no test shows it yet, so start with a
failing one. In `Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary/Mqtt5BrokerConnection.cs`,
`Mqtt5OutboundDeliveries.RunAsync` catches only its own cancellation, so a write that throws faults
`deliveriesRunning`. `ServeClientAsync` then awaits `StopDeliveriesAsync` before `EndConnection`, and
`SendFarewellAsync` awaits it too: the exception is thrown there and `EndConnection` never runs. The
session stays held, the Will is not published (section 3.1.2.5), and a later `CONNECT` for the identifier
waits for a registration that never ends, then closes with no reply after its head timeout.

## Acceptance criteria

- [ ] A test whose delivery write throws `IOException` shows the Will is published and the client
      identifier is no longer connected.
- [ ] A test shows a later `CONNECT` for that identifier is answered `CONNACK` Success.
- [ ] The exception of the failed write is still thrown by `ServeAsync` or noted in the exchange log.
- [ ] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests -warnaserror` is clean and
      the fast tests pass.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
