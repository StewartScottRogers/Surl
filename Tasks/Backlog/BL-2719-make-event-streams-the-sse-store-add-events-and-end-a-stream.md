---
id: BL-2719
title: Make event streams the sse store: add events and end a stream while it is open
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2717]
touches: [Application/Surl.Composition.Stores.UnitLibrary/ServerSentEventStoreRegistration.cs, Application/Surl.Composition.Stores.UnitTests/ServerSentEventStoreOperationsTests.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed:
---
# BL-2719 — Make event streams the sse store: add events and end a stream while it is open

## Goal

The event streams are the `sse` store. A test adds an event to an open stream, ends a stream on cue, lists streams and their readers, and resets, snapshots or restores the store, all through every host's generic store operations. Each event sent is published.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 12 ("end the stream on cue"; the agent twin wants more than "one exchange" in `get_exchanges`). ADR-0220 (BL-2715) names the operations and events.

ADR-0200 says how a store is registered and described as data. The `routes` store (`ScriptedResponseStoreRegistration`) is the nearest model. A stream added by a seed with no file is allowed when ADR-0220 says so, so a test can build a stream entirely from `--seed sse:add_event;...`.

## Acceptance criteria

- [ ] `ServerSentEventStoreRegistration` describes the operations ADR-0220 names, and `run_store_operation` runs them (tests in `ServerSentEventStoreOperationsTests.cs`).
- [ ] `add_event` on an open stream reaches the waiting reader, and `end_stream` ends it so the next `GET` is `204` (tests).
- [ ] Each event sent and each reconnection publishes the change ADR-0220 names (a test).
- [ ] Reset returns each stream to its start state, and snapshot and restore give back added events (tests).
- [ ] `Application/Surl.Composition.UnitLibrary/CLAUDE.md` lists the store.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
