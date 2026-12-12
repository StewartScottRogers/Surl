---
id: BL-2834
title: Add the compression-dictionaries store: add, remove, list, read uses, events
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2670]
touches: [Application/Surl.Composition.Stores.UnitLibrary/CompressionDictionaryStoreRegistration.cs, Application/Surl.Composition.Stores.UnitTests/CompressionDictionaryStoreRegistrationTests.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2834 — Add the compression-dictionaries store: add, remove, list, read uses, events

## Goal

The `compression-dictionaries` store holds the dictionary rules, adds and removes them while an instance runs, lists them with their current hashes, and reads each dictionary answer and miss.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4. ADR-0214 (BL-2668) decides it.

ADR-0214 decision 8 fixes the operations (`add_dictionary`, `remove_dictionary`, `list_dictionaries`, `read_uses`), the change names `Seeded`, `Removed`, `Used`, `Missed`, `Reset` and `Restored`, reset and snapshot rules, and the 16-rule limit. The `Surl.Composition.Stores` registration is `CompressionDictionaryStoreRegistration`; follow `ServerSentEventStoreRegistration` (ADR-0220) for shape. Depends on BL-2670 for the rules the HTTP server reads. Oracle: ADR-0214 and ADR-0200.

## Acceptance criteria

- [x] Each operation, with its refusals naming the argument, is covered (tests).
- [x] `list_dictionaries` shows `sha256_hex` of the file now, and a `put_file` of the dictionary changes it (a test).
- [x] `Used` and `Missed` events carry the reasons ADR-0214 names, and reads publish nothing (tests).
- [x] Reset keeps rules from the option and removes the others; snapshot and restore round-trip every rule (tests).
- [x] `Application/Surl.Composition.UnitLibrary/CLAUDE.md` lists the store.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Composition.Stores.UnitLibrary` stays at 100% line and branch coverage.

## Notes

Built `CompressionDictionaryStoreRegistration` (store `compression_dictionaries`; ADR-0214 Amendment 3 records the name, events and reasons). To make the rules runtime-mutable and record uses, `CompressionDictionaryRules`, `CompressionDictionaryHandler`, `CompressionDictionaryUse` and `CompressionDictionaryListing` in `Surl.Protocol.Http` changed too. Coverage measured: Surl.Composition.Stores.UnitLibrary 100 line, 100 branch; Surl.Protocol.Http.UnitLibrary 100 line, 100 branch. Registering the store in `ComposeStores` is BL-2893 (waits on BL-2671).

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. compression_dictionaries store: add_dictionary, remove_dictionary, list_dictionaries, read_uses, used/missed events, reset/snapshot/restore
