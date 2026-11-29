---
id: BL-2281
title: Bound the records a SignalR Long Polling connection queues while no poll takes them
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2258]
touches: [Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests]
requirement: NFR-017
created: 2026-11-29
completed:
---
# BL-2281 — Bound the records a SignalR Long Polling connection queues while no poll takes them

## Goal

A Long Polling connection whose client posts invocations and never polls holds at most `SignalRHubSession.MaxUnsentBytes` (1048576) bytes of records no poll has taken, and ends past that.

## Context

Found while working BL-2258 (2026-11-29), by reading the code; nothing was run. `SignalRLongPollingTransport.WriteRecordAsync` only enqueues and returns at once, so `SignalRHubSession` counts the record as written and its `unsentBytes` never grows; the records the session sends itself are never counted against the bound either. A client that keeps posting resets the 30 s client timeout, so the queue grows without limit. ADR-0119 decision 7 and its Amendment 2, point 2, cap the bytes queued and not yet written. Decide where the Long Polling bytes are counted and how the connection ends (the protocol-error hub Close marked `AtLimit()` is what the slow consumer gets today), and say it in Notes and the library's `CLAUDE.md`. Stand-in: a test whose client never polls sees the connection end; nothing new to seed or reset.

## Acceptance criteria

- [ ] A test of a Long Polling connection that is posted invocations and never polled shows the connection ending once the untaken records would pass 1048576 bytes.
- [ ] A test shows a connection whose polls take the records is not ended after more than 1048576 bytes in total.
- [ ] The library's `CLAUDE.md` states the bound for Long Polling.
- [ ] `dotnet build Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests -warnaserror` is clean and the library's fast tests pass.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
