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
completed: 2026-11-29
---
# BL-2258 — Bound by one second the SignalR poll answer that carries a limit's hub Close

## Goal

The Long Polling answer that carries the hub Close of a session ended for a limit is given up one second after its write begins, and the connection is then closed without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2225 (2026-11-29), by reading the code; nothing was run. `SignalRLongPollingTransport.WriteEndAsync` only queues the hub Close, so the session never waits on the client. The poll answer that carries it (`SignalRRequestAnswerer.PollAnswer`) does not set `HttpAnswer.AsksForWriteDeadline`, so a client that stops reading holds that limit reply until `--idle-timeout` or `--max-time` (ADR-0006 section 5). `SignalRPollResult` does not say whether its records hold a limit's end. The deadline of an HTTP answer starts when its write begins, which may be after the violation when no poll was waiting; record that choice. Also decide, and say in Notes, what the farewell to a Long Polling poll does: it was not examined. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test of a poll answer carrying a limit's hub Close whose write never completes shows the exchange ending once one second has passed on a fake `TimeProvider`, and not before, with an exchange-log note and no abort.
- [x] A test shows a poll answer written in time sends the same bytes as before.
- [x] A test shows a poll answer carrying no limit's end has no write deadline.
- [x] The library's `CLAUDE.md` and the doc comment of `SignalRLongPollingTransport` say which poll answers have the deadline.
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests -warnaserror` is clean and the library's fast tests pass.

## Notes

- Plan: `SignalRPollResult.CarriesLimitClose`, set by `SignalRLongPollingTransport.WriteEndAsync` from
  `end.IsAtLimit` when a hub Close is queued; `PollAnswer` passes it to `HttpAnswer.AsksForWriteDeadline`.
  `Surl.HttpServing` already notes the miss and closes without aborting, so it is unchanged.
- Choice: the deadline starts when the answer's write begins, not at the violation. It is the HTTP
  answer's own deadline (ADR-0006 section 5); the session only queues, and no poll may be waiting at the
  violation. No new ADR: this applies ADR-0006 section 5 to one more answer, and
  `Documentation/Planning/Decisions` is in BL-2244's `touches`.
- Choice: a limit's end with no hub Close (the handshake timeout) is answered `204` and has no deadline.
- Farewell: no change and no deadline. A Long Polling session runs on the shutdown token, so its farewell
  only happens at shutdown, which also cancels the waiting poll's request; nothing is written to the poll
  (`AnswerAsync_LongPollingShutdownWhileAPollWaits_WritesNoFarewellToIt`). Delivering it would need a
  write outside the exchange's token, which `Surl.HttpServing` does not offer.
- The never-completing write in the test gives up when its token is cancelled, as a socket write does;
  `Surl.HttpServing`'s deadline cannot end a write that ignores its token.
- Gates: `dotnet build` 0 warnings; all fast tests pass (SignalR 575); library coverage 100% line and
  branch, 0 failing members.
- Filed BL-2277 (Long Polling's untaken records are unbounded) and BL-2278 (a hub Close queued with no
  poll waiting is dropped, the next poll `404`).

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. A Long Polling poll answer carrying a limit's hub Close is given up one second after its write begins and the connection closed without an abort
