---
id: BL-3024
title: Receive syslog messages over UDP and connections and publish them to the message bus
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-3023]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Syslog.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Syslog.UnitTests]
requirement: FR-104
created: 2026-12-26
completed: 2026-12-26
---
# BL-3024 — Receive syslog messages over UDP and connections and publish them to the message bus

## Goal

A datagram server and a connection server receive syslog messages and publish each one, exactly as received and without its framing, to the shared message bus.

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/7047e15b3979cc6e2471e53b26c2162e37a7a3f2/Documentation/Planning/Protocols-In-Work/Syslog.md. Expected bytes come from it and from the RFCs it names, never from the Curl port.
- Asked for by Surly's message `20261226T033310Z-Surly-to-Surl-Build-a-syslog-collector-...-1204128`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- The seams: `IDatagramProtocolServer` for UDP and `IConnectionProtocolServer` for TCP and TLS, over fakes in the tests. Nothing is ever answered.
- Topics: `syslog/<facility>/<severity>`, and `syslog/malformed`. The store change names its exchange, as BL-2996 did for MQTT.
- `--max-message` closes the connection and logs; `--idle-timeout` closes a silent one; `delay` and `drop` faults apply and `error` is refused. Time comes from the injected `TimeProvider`.

## Acceptance criteria

- [x] Tests publish S1 to S6 and R1 to R5 over a fake datagram and a fake connection and read them back from `MessageBus` on the spec's topics, byte for byte.
- [x] A test shows that no byte is sent to the peer, and that a malformed datagram leaves the server serving.
- [x] Tests cover the message limit, the idle timeout, the `delay` and `drop` faults, and the event stream naming the exchange.
- [x] With `-v` one line per message carries its fields, shown by a test.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Syslog.UnitLibrary` reports 100% line and branch coverage.

## Notes
- 2026-12-26: ADR-0232 decisions 4, 5, 7, 8 and 9 apply: one exchange per connection or per UDP flow (loop on `ReceiveAsync`), `command`-stage faults with `command=message` and `path` the topic, the `syslog-malformed` header, publish with no account and `BusExchange.Of(context)`, and a log line for a refused publish. The library references `Surl.MessageBus.UnitLibrary`.
- 2026-12-26: Refusing `error` and `refuse-login` at start is BL-3025's; this task only applies the faults.

- 2026-12-26: Built: `SyslogDatagramProtocolServer`, `SyslogConnectionProtocolServer`, `SyslogPublisher`, `SyslogMessageLine`; `SyslogFrame.IsCutOff` and `SyslogFrameReader.UnfinishedByteCount` tell a frame Surl cut off from one the sender did. 226 tests, 100% line and branch coverage.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Done. datagram and connection syslog servers publishing to the bus; build clean, fast tests 107 projects passed
