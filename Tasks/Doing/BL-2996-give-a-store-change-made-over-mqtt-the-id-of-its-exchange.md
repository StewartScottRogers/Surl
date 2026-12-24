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
completed:
---
# BL-2996 — Give a store change made over MQTT the ID of its exchange

## Goal

A test can tie a bus change to the MQTT request that made it.

## Context

Found by BL-2991 by reading the code: no server passes a `BusExchange`. `MqttHeldSubscription`, `MqttBusRetainedMessages` and `MqttPacketResponder` (`bus.Publish(message, account)`), and `Mqtt5BrokerState` (`Bus.Connect(account)`, for a session that may outlive its exchange) record bus changes with a null `ExchangeId`.

## Acceptance criteria

- [ ] A named test that failed before the fix shows an MQTT 3.1.1 and an MQTT 5 publish and subscribe recording bus changes with the ID of their exchange.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
