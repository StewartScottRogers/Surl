---
id: BL-2951
title: Keep the bus save uncancelled in the MQTT 5, AMQP 0 and AMQP 1 servers when shutdown cancels the exchange
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests, Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2951 — Keep the bus save uncancelled in the MQTT 5, AMQP 0 and AMQP 1 servers when shutdown cancels the exchange

## Goal

A message these servers have received and published as shutdown cancels its exchange is written to the data directory, so it is there after a restart.

## Context

Found while doing BL-2950, which fixed the same thing in the MQTT 3.1.1 server: `Mqtt5BrokerConnection.cs`, `Amqp0BrokerConnection.Exchanges.cs` and `Amqp1ContainerConnection.Transfers.cs` pass the exchange's cancellation token to `MessageBus.SaveChangesAsync`, and there is no later save at shutdown. `Surl.Protocol.Mqtt.UnitTests/PublishAtShutdownTests.cs` shows how to pin it without a network. The mail servers pass their token to `MailStore.SaveChangesAsync` in the same way (`SmtpSession`, `ImapSession`, `Pop3Session`); check them and file a task if they lose mail the client was told was accepted.

## Acceptance criteria

- [x] For each of the three servers, a unit test with no network cancels the exchange as a publish is received and reads the message back from the bus files.

## Notes

**Fix.** All three servers now save the bus with `CancellationToken.None`; each helper is the one
`SaveChangesAsync` call of its server (the AMQP 0 exchange-table save takes no token). AMQP 1 had a second
loss: it took its state gate with the exchange token, so a `transfer` read as shutdown cancelled the
exchange was never published. A frame already read now takes the gate uncancellably; writes stay
cancellable. All three new tests failed before the change.

**Mail servers: no change, no task.** None can lose mail the client was told was accepted. SMTP, IMAP and
POP3 save the store before the accepting reply (`250`, tagged `OK`, `+OK`), and a cancelled save throws
`OperationCanceledException`, which their catch blocks let through, so the reply is never written.

**Follow-ups.** BL-2954 (MQTT 5 Will never saved), BL-2955 (STOMP, NATS, Kafka, Redis, WAMP never save).
## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. The MQTT 5, AMQP 0 and AMQP 1 servers write a received publish to the data directory even when shutdown cancels the exchange
