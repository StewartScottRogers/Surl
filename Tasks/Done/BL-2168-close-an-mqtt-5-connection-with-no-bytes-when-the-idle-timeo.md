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
completed: 2026-11-28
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

- [x] A test with an exchange cancelled for a limit shows no byte is written after `CONNACK` and the Will
      is published.
- [x] A test shows a server shutdown still sends `DISCONNECT` `0x8B`.
- [x] The `Mqtt5Broker` doc comment states both answers.
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests -warnaserror` is clean and
      the fast tests pass.

## Notes

- No later ADR amends ADR-0093 decision 8's `--idle-timeout` and `--max-time` rows, so no new ADR: the
  code now does what the table says. The server-stopping row of decision 6 is unchanged.
- An exchange cancelled for a limit still ends by throwing, as before; `Surl.Core` closes the connection
  gracefully on that.
- The sending of deliveries is now linked to the exchange's token, so a message published between the
  cancellation and the broker acting on it is not written.
- A delivery still writing that does not stop gets `FarewellWriteDeadline` (one second) and is then no
  longer waited for. Without it, removing the `DISCONNECT` from the limit path would have removed the only
  bound on that wait (ADR-0006 section 5's pattern).
- A test of a stopping server now sets `ShutdownToken` too (`ServerStoppingContext`); before, the tests
  could not tell a stop from a limit.
- Tests: `Mqtt5BrokerTests.Limits.cs` (the limit), `Mqtt5BrokerTests.ServeAsync_ServerStopping_SendsDisconnectServerShuttingDown_MQTT5_3_14_2_1_2`
  (the stop), `Mqtt5WebSocketServerTests.ServeAsync_ExchangeCancelledForALimit_WritesNeitherADisconnectNorAClose`.
  Library measured at 100% line and branch coverage, 0 failing members.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. An mqtt5 exchange cancelled for --idle-timeout or --max-time closes with no bytes and publishes the Will; a stopping server still sends DISCONNECT 0x8B.
