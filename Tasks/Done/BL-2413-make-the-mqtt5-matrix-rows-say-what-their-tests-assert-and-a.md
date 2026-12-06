---
id: BL-2413
title: Make the Mqtt5 matrix rows say what their tests assert and add the five missing Mqtt5 tests
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests, Documentation/Conformance/Extended/Mqtt5.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2413 — Make the Mqtt5 matrix rows say what their tests assert and add the five missing Mqtt5 tests

## Goal

Every `Documentation/Conformance/Extended/Mqtt5.md` row below is proved by the tests its "Covered by" cell names.

## Context

Found by the matrix-assertion audit of 2026-12-05, which read every row against the tests it cites. Rules: add tests only and change no production code; if a new test fails, the code disagrees with the row, so leave that test out, change neither code nor row, and file a task naming the failure. A Curl-port live test is never proof (ADR-0083). Check each finding before acting; if one is wrong, say so in the Log and skip it. Tests are in `Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests`.

1. **MQTT-3.8.3-2 and MQTT-3.10.3-2** say an empty SUBSCRIBE or UNSUBSCRIBE "is a Malformed Packet"; `Mqtt5PacketDecoderTests.cs:159` and `:181` assert `Mqtt5PacketFault.ProtocolError(...)`. Re-word both rows to "is a Protocol Error (`0x82`)".
2. **The Reason String / User Property family**: MQTT-3.1.2-29, 3.2.2-19, 3.2.2-20, 3.4.2-2/-3, 3.5.2-2/-3, 3.6.2-2/-3, 3.7.2-2/-3, 3.9.2-1/-2, 3.11.2-1/-2, 3.14.2-3/-4, 3.15.2-2/-3 claim no Reason String or User Property takes a packet past the client's Maximum Packet Size (or is sent under Request Problem Information 0). No cited test sends either on the CONNECT. Add `Mqtt5BrokerTests.ServeAsync_PacketsWithTheClientsMaximumPacketSizeAndRequestProblemInformation0_CarryNoReasonStringOrUserProperty`: CONNECT with a small Maximum Packet Size and Request Problem Information 0, a refused SUBSCRIBE and a QoS 1 PUBLISH with no subscriber; assert the SUBACK and PUBACK carry Property Length 0. Cite it in every row of the family.
3. **MQTT-3.1.2-25** "discarded unsent and treated as delivered": the only cited test (`Mqtt5BrokerTests.Publish.cs:399-415`) is QoS 0. Add `ServeAsync_QualityOfService1MessageOverTheSubscribersMaximumPacketSize_FreesItsSlotAsDelivered` (Receive Maximum 1; an oversize QoS 1 PUBLISH, then a small one arrives without a PUBACK for the first).
4. **MQTT-3.1.3-10** Will User Properties keep their order: `Mqtt5BrokerTests.cs:421` uses one property. Give the Will two User Properties and assert their order.
5. **MQTT-1.5.7-1** both strings of a UTF-8 String Pair follow the string rules: add `Mqtt5BodyReaderTests.ReadProperties_UserPropertyWithANullInItsValue_IsMalformed0x81`.
6. **MQTT-4.4.0-1** "never at another time": add a test that leaves a QoS 1 PUBLISH unacknowledged, advances the `ManualTimeProvider` far past any timer and asserts no further bytes.

## Acceptance criteria

- [x] MQTT-3.8.3-2 and MQTT-3.10.3-2 say "Protocol Error (`0x82`)".
- [x] The new Maximum-Packet-Size/Request-Problem-Information test passes and is cited in all 21 rows of item 2.
- [x] The tests of items 3 to 6 exist, pass, and are cited in their rows.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Mqtt5 matrix rows re-worded and cite the five new tests; 519 Mqtt5 tests pass
