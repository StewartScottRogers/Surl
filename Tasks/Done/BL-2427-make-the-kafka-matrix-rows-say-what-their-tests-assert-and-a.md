---
id: BL-2427
title: Make the Kafka matrix rows say what their tests assert and add the topic-name, fetch and offset tests
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitTests, Protocols/Messaging/Surl.MessageBus.UnitTests, Documentation/Conformance/Extended/Kafka.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2427 — Make the Kafka matrix rows say what their tests assert and add the topic-name, fetch and offset tests

## Goal

Five `Kafka.md` rows are proved by the tests they cite.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure. A Curl-port live test is never proof (ADR-0083). Check each finding first.

1. **Guide-Tls-1** cites only Curl-port tests. Cite a unit test of the implicit-TLS wrapper that covers `kafkas` (e.g. a `TlsContractTests` or `ImplicitTlsSchemeServer` test with a `kafkas` row); if none exists, say in the row which shared ADR-0010 tests cover implicit TLS, and keep the port tests as live evidence only. Also drop the port test as proof from **Guide-Framing-1**.
2. **Guide-Metadata-6**: `ServeAsync_InvalidTopicName_IsInvalidTopicException` tests only `no/slash`. Make it a data-row test over `.`, `..`, the empty name, a 250-character name and `no/slash`.
3. **Guide-Fetch-6** "creates nothing": in the unknown-topic data row of `ServeAsync_ATopicOrPartitionThatCannotBeRead_IsAnsweredWithItsError`, assert the bus's topics are unchanged.
4. **Surl-Offsets-1** "never expire by time": add `GetCommittedOffset_AfterDaysOfClockAdvance_StillReturnsTheEntry` in `Surl.MessageBus.UnitTests`.

## Acceptance criteria

- [x] Guide-Tls-1 and Guide-Framing-1 cite no Curl-port test as proof.
- [x] The tests of items 2 to 4 exist, pass and are cited in their rows.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Five Kafka matrix rows now cite tests that assert them: topic-name data rows, fetch creates nothing, offsets survive clock advance, kafkas TLS scheme pinned
