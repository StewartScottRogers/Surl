---
id: BL-2168
title: Close an MQTT 5 connection with no bytes when the idle timeout or maximum duration cancels it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests]
requirement: none
created: 2026-11-28
completed:
---
# BL-2168 — Close an MQTT 5 connection with no bytes when the idle timeout or maximum duration cancels it

## Goal

When `Surl.Core` cancels an `mqtt5` exchange for `--idle-timeout` or `--max-time`, the broker writes
nothing, publishes the Will and does not tell the client the server is shutting down.

## Context

Found while working BL-2142 (2026-11-28), by reading the code; no test shows it yet, so start with a
failing one. ADR-0093's table of limits says `--idle-timeout` and `--max-time` are "close with no bytes"
(the Will published for `--max-time`). `Mqtt5BrokerConnection.ServeClientAsync` sends `DISCONNECT` `0x8B`
Server shutting down for any cancellation of `ExchangeContext.CancellationToken`, without looking at
`ExchangeContext.IsCancelledForALimit`, which `Amqp1ContainerConnection` uses for the same distinction.
Check no later ADR amends that table.

## Acceptance criteria

- [ ] A test with an exchange cancelled for a limit shows no byte is written after `CONNACK` and the Will
      is published.
- [ ] A test shows a server shutdown still sends `DISCONNECT` `0x8B`.
- [ ] The `Mqtt5Broker` doc comment states both answers.
- [ ] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests -warnaserror` is clean and
      the fast tests pass.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
