---
id: BL-3003
title: Give a received telemetry export and a compression dictionary use the ID of their exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests, Protocols/Http/Surl.Otlp.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitLibrary]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-3003 — Give a received telemetry export and a compression dictionary use the ID of their exchange

## Goal

A test can tie a received telemetry export, and a use or miss of a compression dictionary, to the request that made it.

## Context

Found by BL-2991 by reading the code: `OtlpTelemetryStore` publishes a received export, and `CompressionDictionaryStoreRegistration` publishes a use or a miss, with a null `ExchangeId`. Seeding, reset and restore stay null.

## Acceptance criteria

- [x] A named test that failed before the fix shows a received export recording its store change with the ID of its exchange.
- [x] A named test that failed before the fix shows the same for a compression dictionary use and a miss.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

`OtlpReceiver.Receive` takes an optional exchange ID and passes it on in `OtlpExport`; `CompressionDictionaryUse` carries one too, and the HTTP server and HTTP/3 give both their exchange's. Tests: `HttpStoreChangeExchangeIdTests` (both failed on a null ID before the fix). `Measure-CodeQuality.ps1 -Library Surl.Composition.Stores.UnitLibrary,Surl.Otlp.UnitLibrary,Surl.Protocol.Http.UnitLibrary`: 0 failing members. A search of every `new StoreChangedEvent` found one more gap, the OAuth 2.0 books: BL-3006.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Fixed; format and build clean, fast suite 40601 passed, 0 failed, 12 skipped.
- 2026-12-24: Doing -> Done. Telemetry exports and compression dictionary uses carry the ID of their request
