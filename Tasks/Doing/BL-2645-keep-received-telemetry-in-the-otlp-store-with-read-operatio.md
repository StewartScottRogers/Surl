---
id: BL-2645
title: Keep received telemetry in the otlp store with read operations and events
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2644]
touches: [Application/Surl.Composition.Stores.UnitLibrary/OtlpStoreRegistration.cs, Application/Surl.Composition.Stores.UnitTests/OtlpStoreOperationsTests.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed:
---
# BL-2645 — Keep received telemetry in the otlp store with read operations and events

## Goal

Every export the receiver accepts is kept in the `otlp` store, within the bounds ADR-0212 fixes. A test reads the spans, metrics and logs back through every host's generic store operations, waits for the store change, and resets, snapshots or restores the store.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 23 ("keep what arrived for the test to read (store events, the control endpoint, surl-mcp)"). ADR-0212 (BL-2641) names the operations. ADR-0200 says how a store is registered and described. The `routes` store (`ScriptedResponseStoreRegistration`) is the model for a store a server fills with requests.

## Acceptance criteria

- [ ] `OtlpStoreRegistration` describes the read operations ADR-0212 names (for example `read_spans`, `read_metrics`, `read_logs`), each filterable as it decides, and `run_store_operation` runs them (tests in `OtlpStoreOperationsTests.cs`).
- [ ] Each accepted export publishes one `StoreChangedEvent` whose `Name` is `<signal>/<sequence>/<record count>` and `ByteCount` the body size (a test).
- [ ] The oldest records are dropped past the bound, and a read says that some were dropped (a test).
- [ ] Reset empties the store, and snapshot and restore give back the records (tests).
- [ ] `Application/Surl.Composition.UnitLibrary/CLAUDE.md` lists the store, and it is held only by an instance with a receiver.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.
- [ ] The operations are `read_spans`, `read_metrics`, `read_logs`, `list_exports`, `add_export` and `clear`, with the filters, `after`, `limit` (1 to 1000, default 100) and `dropped` of ADR-0212 decision 6 (tests).
- [ ] `add_export` decodes through the same code as a posted export, refuses a malformed one with its reason, and publishes `Seeded`; `clear` and a reset publish `Reset` with `Name` `otlp` (tests).
- [ ] The store keeps at most 10,000 span, 10,000 metric and 10,000 log records, in memory even with `--directory`, and a reset sets the sequence back to 1 (tests).

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0212 (BL-2641) decided: the store's event is `Written` with `Name` `<signal>/<sequence>/<record count>` (for example `traces/12/3`) and `ByteCount` the body size, so the count is read from the name; bounds are 10,000 per signal; operations are as listed.
- 2026-12-12: Backlog -> Doing.
