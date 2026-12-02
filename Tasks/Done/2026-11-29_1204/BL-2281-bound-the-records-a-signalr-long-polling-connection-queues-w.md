---
id: BL-2281
title: Bound the records a SignalR Long Polling connection queues while no poll takes them
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2258]
touches: [Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests, Documentation/Planning/Decisions/ADR-0119-how-the-signalr-server-answers-signalr-and-signalrs.md, Documentation/Planning/Decisions/README.md]
requirement: NFR-017
created: 2026-11-29
completed: 2026-11-29
---
# BL-2281 — Bound the records a SignalR Long Polling connection queues while no poll takes them

## Goal

A Long Polling connection whose client posts invocations and never polls holds at most `SignalRHubSession.MaxUnsentBytes` (1048576) bytes of records no poll has taken, and ends past that.

## Context

Found while working BL-2258 (2026-11-29), by reading the code; nothing was run. `SignalRLongPollingTransport.WriteRecordAsync` only enqueues and returns at once, so `SignalRHubSession` counts the record as written and its `unsentBytes` never grows; the records the session sends itself are never counted against the bound either. A client that keeps posting resets the 30 s client timeout, so the queue grows without limit. ADR-0119 decision 7 and its Amendment 2, point 2, cap the bytes queued and not yet written. Decide where the Long Polling bytes are counted and how the connection ends (the protocol-error hub Close marked `AtLimit()` is what the slow consumer gets today), and say it in Notes and the library's `CLAUDE.md`. Stand-in: a test whose client never polls sees the connection end; nothing new to seed or reset.

## Acceptance criteria

- [x] A test of a Long Polling connection that is posted invocations and never polled shows the connection ending once the untaken records would pass 1048576 bytes.
- [x] A test shows a connection whose polls take the records is not ended after more than 1048576 bytes in total.
- [x] The library's `CLAUDE.md` states the bound for Long Polling.
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests -warnaserror` is clean and the library's fast tests pass.

## Notes

Decided by Claude under Stewart's delegation; recorded as ADR-0119 Amendment 3.

- **Where the bytes are counted:** in `SignalRLongPollingTransport`, which alone knows what a poll has taken.
  `ISignalRHubTransport.WriteRecordAsync` became `TryWriteRecordAsync`; only Long Polling returns false.
- **How the connection ends:** as a slow consumer, the protocol-error hub Close marked `AtLimit()`, queued on top of
  the bound. Every record after the first refused one is refused, so no poll sees records with a gap.
- **What counts:** every record (broadcasts, the session's own, Pings). A waiting poll takes the next record however
  long, so a polling client still gets a `Collect` result past 1 MiB; a broadcast past 1 MiB is still refused by the
  session's own cap.
- **Added to `touches`:** ADR-0119 and the decisions `README.md`, for the amendment. No task in Doing named them.
- **Tests:** `SignalRHttpTransportsTests.UntakenRecords.cs` (the never-polled test failed before the change) and
  `SignalRLongPollingTransportTests`. Verify: build clean, format clean, 31561 fast tests passed, 3 skipped; no
  uncovered line or branch in the SignalR library.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. A Long Polling connection that is never polled holds at most 1048576 bytes of untaken records and ends past that.
