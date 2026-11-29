---
id: BL-2258
title: Bound by one second the SignalR poll answer that carries a limit's hub Close
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2225]
touches: [Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests]
requirement: NFR-017
created: 2026-11-29
completed:
---
# BL-2258 — Bound by one second the SignalR poll answer that carries a limit's hub Close

## Goal

The Long Polling answer that carries the hub Close of a session ended for a limit is given up one second after its write begins, and the connection is then closed without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2225 (2026-11-29), by reading the code; nothing was run. `SignalRLongPollingTransport.WriteEndAsync` only queues the hub Close, so the session never waits on the client. The poll answer that carries it (`SignalRRequestAnswerer.PollAnswer`) does not set `HttpAnswer.AsksForWriteDeadline`, so a client that stops reading holds that limit reply until `--idle-timeout` or `--max-time` (ADR-0006 section 5). `SignalRPollResult` does not say whether its records hold a limit's end. The deadline of an HTTP answer starts when its write begins, which may be after the violation when no poll was waiting; record that choice. Also decide, and say in Notes, what the farewell to a Long Polling poll does: it was not examined. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A test of a poll answer carrying a limit's hub Close whose write never completes shows the exchange ending once one second has passed on a fake `TimeProvider`, and not before, with an exchange-log note and no abort.
- [ ] A test shows a poll answer written in time sends the same bytes as before.
- [ ] A test shows a poll answer carrying no limit's end has no write deadline.
- [ ] The library's `CLAUDE.md` and the doc comment of `SignalRLongPollingTransport` say which poll answers have the deadline.
- [ ] `dotnet build Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests -warnaserror` is clean and the library's fast tests pass.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
