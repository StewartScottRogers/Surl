---
id: BL-2225
title: Bound the SignalR Server-Sent Events limit and farewell writes by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2218]
touches: [Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-29
---
# BL-2225 — Bound the SignalR Server-Sent Events limit and farewell writes by one second

## Goal

A SignalR Server-Sent Events session ended for a limit, or by the farewell, gives up on its hub Close one second after the end is decided, and notes the missed deadline in the exchange log. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while reviewing BL-2217 (2026-11-28), by reading the code; nothing was run. In `Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary/SignalRServerSentEventsTransport.cs`, `WriteEndAsync` ignores its `endDeadline` and awaits the hub Close's write under the exchange's token, so a client that stops reading its event stream holds a session ended for a limit (ADR-0006 section 5 and amendment 3) past one second. BL-2217 and BL-2218 bound the WebSocket transport only. `SignalRLongPollingTransport.WriteEndAsync` only queues the records for a poll; check whether the answer that carries them needs the deadline too and say so in Notes. Check first what the farewell does over this transport, whose exchange token is already cancelled. Start with a failing test. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

Added by BL-2218 (2026-11-29): `SignalRHubSession` leaves a stalled write queued ahead of the end behind only over a transport whose `ISignalRHubTransport.AppliesEndWriteDeadline` is true; it is false here, so the session still waits for such a write with no deadline. Making it true also means `WriteEndAsync` writes nothing once `endDeadline` has passed, and the answer's last chunk (`Surl.HttpServing`'s `Http1AnswerWriter`) must not be written over the stalled write either; check that.

## Acceptance criteria

- [x] A test over the Server-Sent Events transport whose write never completes shows a session ended for a message past `--max-message` ends once one second has passed on a fake `TimeProvider`, and not before, with an exchange-log note that the deadline passed.
- [x] A test shows a hub Close written in time sends the same bytes as before.
- [x] The doc comments of `SignalRHubSession`, `SignalRSessionEnd` and `ISignalRHubTransport` and the library's `CLAUDE.md` say which transports apply the write deadline, as the code then has it.
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests -warnaserror` is clean and the library's fast tests pass.

## Notes

Decided by Claude under Stewart's delegation, applying ADR-0006 section 5 and amendment 3 and ADR-0119 amendment 2 as written, so no new ADR.

- **Farewell before this task (read in the code, then shown by failing tests):** it was never written over Server-Sent Events. `WriteEndAsync` wrote it under the exchange's token, already cancelled, so the write threw. It now runs on the one-second deadline, cut short by shutdown when a limit cancelled the exchange, as over WebSockets. Written in time, the stream ends as before: the last chunk rides the cancelled token and the exchange ends as cancelled.
- **Past the deadline:** the transport sets `MissedEndWriteDeadline`, and the streamed body throws `SignalREventStreamAbandonedException`, so `Http1AnswerWriter` writes no last chunk over the stalled write. `SignalRProtocolServer` catches it and returns, so the engine disposes the connection with no abort. This needed no change to `Surl.HttpServing`.
- **Long Polling:** `WriteEndAsync` only queues, so the session never waits on the client. The poll answer that carries a limit's hub Close does need a bound (ADR-0006 section 5) and has none: `PollAnswer` does not set `AsksForWriteDeadline`. Filed as BL-2258.
- **Left outside the deadline:** the last chunk after an end completed in time. Bounding it needs the HTTP writer, so it is BL-2257.
- **Checks:** `dotnet build` clean, `dotnet format --verify-no-changes` clean, the solution's fast tests pass (SignalR 565, run 15 times), `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.SignalR.UnitLibrary` reports 0 failing members.

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. A SignalR event stream ended for a limit, or by the farewell, gives up on its hub Close after one second, notes it and closes without a last chunk or an abort; the farewell is now written.
