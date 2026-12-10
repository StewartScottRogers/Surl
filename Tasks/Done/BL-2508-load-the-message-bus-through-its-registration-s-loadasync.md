---
id: BL-2508
title: Load the message bus through its registration's LoadAsync
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2481, BL-2500]
touches: [Application/Surl.Composition.UnitLibrary/MessageBusStoreRegistration.cs, Application/Surl.Composition.UnitTests/MessageBusStoreLoadTests.cs]
requirement: FR-058
created: 2026-12-09
completed: 2026-12-09
---
# BL-2508 — Load the message bus through its registration's LoadAsync

## Goal

`MessageBusStoreRegistration.LoadAsync` loads the message bus from `<data directory>/.surl/bus`, and its retained
messages from the older `.surl/mqtt/retained-messages` through `StateRoot`, with the same contents and failure text as
`SurlServerComposition.LoadMessageBusAsync`.

## Context

Part of BL-2472's split (coordinator request 2026-12-09). ADR-0200 decision 2 (folder name `bus`; `StateRoot` is
read-only and exists for exactly this older path), ADR-0100 decision 2.3, ADR-0102 decision 3. Today's loader is
`LoadMessageBusAsync` over `ComposeMessageBusFiles` in `Application/Surl.Composition.UnitLibrary/SurlServerComposition.cs`,
given the `MessageBusConfiguration` and one message bounded by `--max-filesize`; read and call it or its helpers, do
not edit that file. `MessageBusStoreRegistration` is BL-2481's; the folder is BL-2500's `ContentFileSystemStoreFolder`.

`LoadAsync` builds the bus from the folder; a registration built over an existing bus (as `ComposedStores` builds it
today) keeps working. The start still calls the old loader: BL-2473 switches it. A malformed file throws
`StoreLoadException` whose `Reason` is exactly the old `(37)` text's reason.

## Acceptance criteria

- [x] A test over an in-memory `IContentFileSystem` holding `.surl/bus` files shows `LoadAsync` reads the files the old loader reads and yields queues, logs and retained messages equal to the old loader's.
- [x] A test holding only the older `.surl/mqtt/retained-messages` shows those retained messages loaded through `StateRoot`, and nothing written there.
- [x] A test with a malformed bus file shows `StoreLoadException` with the old loader's `<file>` and `<reason>`.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: on-disk formats and messages are unchanged.
- Stand-in: publish over MQTT and consume over AMQP still share one bus loaded once.
- `touches` is narrowed to two files so the five loads run side by side. Add tests only in the new file; do not
  edit shared test helpers or `Application/Surl.Composition.UnitLibrary/CLAUDE.md` (BL-2495 brings it up to date).

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. MessageBusStoreRegistration.LoadAsync loads the bus through IStoreFolder; tests added
