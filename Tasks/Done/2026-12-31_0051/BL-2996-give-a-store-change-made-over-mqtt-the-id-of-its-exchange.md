---
id: BL-2996
title: Give a store change made over MQTT the ID of its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2995]
touches: [Protocols/Messaging/Surl.Protocol.Mqtt.UnitLibrary, Protocols/Messaging/Surl.Protocol.Mqtt.UnitTests, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-2996 — Give a store change made over MQTT the ID of its exchange

## Goal

A test can tie a bus change to the MQTT request that made it.

## Context

Found by BL-2991 by reading the code: no server passes a `BusExchange`. `MqttHeldSubscription`, `MqttBusRetainedMessages` and `MqttPacketResponder` (`bus.Publish(message, account)`), and `Mqtt5BrokerState` (`Bus.Connect(account)`, for a session that may outlive its exchange) record bus changes with a null `ExchangeId`.

## Acceptance criteria

- [x] A named test that failed before the fix shows an MQTT 3.1.1 and an MQTT 5 publish and subscribe recording bus changes with the ID of their exchange.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

- MQTT 3.1.1 passes `BusExchange.Of(context)` to its publish, its held subscription's `Connect` and the one-shot
  retained read. MQTT 5 sets a session's `BusConnection.Exchange` when a connection takes the session up, and
  `CloseSession` sets it to null when it keeps the session with no connection.
- A Will, published at once or after its delay, names the exchange of the client whose Will it is, also when a later
  `CONNECT` or the server stopping is what publishes it: that client's request made the message.
- Left unnamed on purpose: `MqttUpstreamTestCaseServer`'s retained publish, which seeds a test case's data, and a
  session reinstated from a snapshot until a connection takes it up.
- Tests: `MqttExchangeNamingTests` and `Mqtt5BrokerTests.ExchangeNaming`. All 9 new test cases compiled and failed on
  a null exchange ID before the fix. A subscribe's own bus change is the removal of an expired retained message, so
  the subscribe tests use one.
- Coverage measured with the solution's collector: Surl.Protocol.Mqtt.UnitLibrary 100% line and branch (326 tests),
  Surl.Extended.Protocol.Mqtt5.UnitLibrary 100% line and branch (545 tests).

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. A bus change made over MQTT or MQTT 5 names its exchange, a kept session's following the connection that takes it up
