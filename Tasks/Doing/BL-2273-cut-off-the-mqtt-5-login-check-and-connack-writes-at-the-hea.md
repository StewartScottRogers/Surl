---
id: BL-2273
title: Cut off the MQTT 5 login check and CONNACK writes at the head timeout
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed:
---
# BL-2273 — Cut off the MQTT 5 login check and CONNACK writes at the head timeout

## Goal

On `mqtt5`, `mqtt5s` and `mqtt5+ws`, a connection whose `CONNACK` is not written by the first head clock's deadline is closed, whatever it was waiting for.

## Context

ADR-0093's limits table says `--head-timeout` runs from accept to `CONNACK` `0x00`, enhanced authentication included, and past it the connection closes with no bytes. Found by review during BL-2240: `Mqtt5BrokerConnection` passes the head deadline (`headToken`) only to the packet reads and the takeover wait. `CheckLoginAsync`, `Mqtt5EnhancedAuthentication.StepAsync` and the writes of each `AUTH` challenge and of the `CONNACK` take `context.CancellationToken`, so a login delay, or a client that stops reading, is bounded only by the idle timeout and `--max-time`.

Settle, and record in an ADR if it amends ADR-0093 or ADR-0006: what the failed-login delay does when it passes the deadline, and how a refusing `CONNACK`'s own one-second write deadline (ADR-0006 section 5, `Mqtt5BrokerConnection.Farewell.cs`) sits beside the head deadline. A session already opened when the `CONNACK` write is cut off must be closed and its client unregistered, as the `catch` in `AcknowledgeConnectAsync` does.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`.

## Acceptance criteria

- [ ] A test on the injected clock shows a password login check still waiting at the deadline ends the connection with no bytes and a note naming the head timeout.
- [ ] A test shows the same for an enhanced authentication step still waiting at the deadline.
- [ ] A test shows an `AUTH` challenge or accepting `CONNACK` write still blocked at the deadline ends the connection, with the session closed and the client identifier no longer connected.
- [ ] A test shows an exchange cancelled during the login check is not noted as a head timeout.
- [ ] The XML docs of `Mqtt5Broker` and the project's `CLAUDE.md` say the deadline covers the login check and the writes.
- [ ] `dotnet build` is clean, the fast tests are green, and `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Mqtt5.UnitLibrary` shows 100% line and branch coverage.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
