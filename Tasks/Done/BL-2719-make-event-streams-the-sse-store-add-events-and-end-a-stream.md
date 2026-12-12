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
completed: 2026-12-12
---
# BL-2719 — Make event streams the sse store: add events and end a stream while it is open

## Goal

The event streams are the `sse` store. A test adds an event to an open stream, ends a stream on cue, lists streams and their readers, and resets, snapshots or restores the store, all through every host's generic store operations. Each event sent is published.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 12 ("end the stream on cue"; the agent twin wants more than "one exchange" in `get_exchanges`). ADR-0220 (BL-2715) names the operations and events.

ADR-0200 says how a store is registered and described as data. The `routes` store (`ScriptedResponseStoreRegistration`) is the nearest model. A stream added by a seed with no file is allowed when ADR-0220 says so, so a test can build a stream entirely from `--seed sse:add_event;...`.

## Acceptance criteria

- [x] `ServerSentEventStoreRegistration` describes the operations ADR-0220 decision 7 names (`add_stream`, `add_event`, `end_stream`, `list_streams`, `read_connections`), and `run_store_operation` runs them (tests in `ServerSentEventStoreOperationsTests.cs`).
- [x] `add_event` on an open stream reaches the waiting reader, and `end_stream` ends it so the next `GET` is `204` (tests).
- [x] Each `StoreChangedEvent` of ADR-0220 decision 8 is published: `Seeded`, `EventAdded`, `Ended`, `Reset`, `Restored`, `Connected`, `Resumed`, `Restarted` and `EventSent` (with its byte count; a cut by `drop;after-bytes` publishes only whole pieces), and `read_connections` reports the state `open`, `finished`, `ended` or `dropped` (tests).
- [x] `add_stream` takes `text`, `text_base64`, `open`, `retry_ms`, `keepalive_ms`, `pace_ms` and `keep_on_reset` and refuses what decision 7 says; a stream with no text is allowed (a test builds one from `--seed sse:add_stream` alone).
- [x] Reset returns each stream to its start state, and snapshot and restore give back added events (tests).
- [x] `Application/Surl.Composition.UnitLibrary/CLAUDE.md` lists the store.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

Store change names are snake_case (StoreChangeName demands it): seeded, event_added, ended, reset, restored (store) and connected, resumed, restarted, event_sent (HTTP answerer, with the exchange id). The sse store is always present when an http or https listen URL is served (ADR-0220 decision 7): the instance holds an empty ServerSentEventStreams without --sse. Measured 2026-12-12: Surl.Protocol.Http.UnitLibrary 100/100, Surl.Composition.Stores.UnitLibrary 100/100, Surl.Composition.UnitLibrary 100/100.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0220 decided: operations add_stream, add_event, end_stream, list_streams, read_connections; events and states named; criteria adjusted.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. The sse store: add_stream, add_event, end_stream, list_streams and read_connections; events published; reset, snapshot and restore; live add and end on an open stream
