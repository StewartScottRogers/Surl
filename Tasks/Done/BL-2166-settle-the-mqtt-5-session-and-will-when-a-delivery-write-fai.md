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
completed: 2026-11-28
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

- [x] A test whose delivery write throws `IOException` shows the Will is published and the client
      identifier is no longer connected.
- [x] A test shows a later `CONNECT` for that identifier is answered `CONNACK` Success.
- [x] The exception of the failed write is still thrown by `ServeAsync` or noted in the exchange log.
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests -warnaserror` is clean and
      the fast tests pass.

## Notes

- Reproduced first: of the new tests in `Mqtt5BrokerTests.DeliveryFailure.cs`, four failed and the later
  `CONNECT` one hung on the old registration before the fix.
- Fix: the delivery task keeps what it threw instead of faulting, so no await of it throws before the
  session and Will are settled. `ServeAsync` then throws it, ahead of the read's exception, which is the
  precedence the code already had.
- Same defect, fixed with it: a stopping server's `DISCONNECT` `0x8B` that threw also skipped the
  settling. It is now thrown after it.
- Choice: a failed delivery still does not end the connection by itself; reading goes on until the
  connection ends, as before (a reset peer fails the read too). Nothing on the wire changes, so no ADR.
- Pipeline: a one-file bug fix, so planned, implemented and reviewed in the lane without sub-agents. No
  upstream curl conformance run: upstream curl does not speak `mqtt5` (ADR-0083).
- Verified: solution build with `-warnaserror` and format check clean; 31000 fast tests pass in 83
  projects (464 of them in `Surl.Extended.Protocol.Mqtt5.UnitTests`).

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. An mqtt5 delivery that throws no longer skips closing the session, settling the Will or ending the client registration; ServeAsync throws it afterwards
