---
id: BL-2282
title: Decide what a SignalR Long Polling poll gets after its session ended with no poll waiting
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2258]
touches: [Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2026-11-29
completed:
---
# BL-2282 — Decide what a SignalR Long Polling poll gets after its session ended with no poll waiting

## Goal

ADR-0119 states what a Long Polling client receives when its session ends while no poll is waiting, and the server does that.

## Context

Found while working BL-2258 (2026-11-29), by reading the code. `SignalRRequestAnswerer.RunLongPollingAsync` calls `connections.End` as soon as the session returns, so a hub Close queued while no poll waited (`SignalRLongPollingTransport.WriteEndAsync`) is dropped and the next poll is `404` (`AnswerFirstPoll` finds nothing). ADR-0119 Amendment 1, points 3 and 4, say records queue until the next poll and a poll on an ended connection is `204`. Amendment 2, point 1, says the shutdown farewell is written, but over Long Polling it is not: the same shutdown cancels the waiting poll's request (test `AnswerAsync_LongPollingShutdownWhileAPollWaits_WritesNoFarewellToIt`, BL-2258). Judge by ASP.NET Core SignalR's `TransportProtocols.md`. If the connection is kept for a later poll, bound how long it is kept on `ExchangeContext.TimeProvider` and keep the BL-2258 write deadline on a limit's hub Close. Stand-in: a test reads why its connection ended from the next poll, or gets a documented status.

## Acceptance criteria

- [ ] ADR-0119 gains an amendment, marked "Decided by Claude under Stewart's delegation", stating what a poll gets after a session ended with no poll waiting, and that the shutdown farewell is not sent over Long Polling.
- [ ] A test ends a Long Polling session for `--max-message` while no poll waits, then polls and asserts the answer the amendment states.
- [ ] The library's `CLAUDE.md` says the same.
- [ ] `dotnet build Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests -warnaserror` is clean and the library's fast tests pass.

## Notes

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
