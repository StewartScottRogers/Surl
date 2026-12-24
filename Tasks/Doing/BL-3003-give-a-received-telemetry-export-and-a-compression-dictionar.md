---
id: BL-3003
title: Give a received telemetry export and a compression dictionary use the ID of their exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests, Protocols/Http]
requirement: none
created: 2026-12-24
completed:
---
# BL-3003 — Give a received telemetry export and a compression dictionary use the ID of their exchange

## Goal

A test can tie a received telemetry export, and a use or miss of a compression dictionary, to the request that made it.

## Context

Found by BL-2991 by reading the code: `OtlpTelemetryStore` publishes a received export, and `CompressionDictionaryStoreRegistration` publishes a use or a miss, with a null `ExchangeId`. Seeding, reset and restore stay null.

## Acceptance criteria

- [ ] A named test that failed before the fix shows a received export recording its store change with the ID of its exchange.
- [ ] A named test that failed before the fix shows the same for a compression dictionary use and a miss.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
