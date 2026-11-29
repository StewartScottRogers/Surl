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
completed:
---
# BL-2225 — Bound the SignalR Server-Sent Events limit and farewell writes by one second

## Goal

A SignalR Server-Sent Events session ended for a limit, or by the farewell, gives up on its hub Close one second after the end is decided, and notes the missed deadline in the exchange log. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while reviewing BL-2217 (2026-11-28), by reading the code; nothing was run. In `Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary/SignalRServerSentEventsTransport.cs`, `WriteEndAsync` ignores its `endDeadline` and awaits the hub Close's write under the exchange's token, so a client that stops reading its event stream holds a session ended for a limit (ADR-0006 section 5 and amendment 3) past one second. BL-2217 and BL-2218 bound the WebSocket transport only. `SignalRLongPollingTransport.WriteEndAsync` only queues the records for a poll; check whether the answer that carries them needs the deadline too and say so in Notes. Check first what the farewell does over this transport, whose exchange token is already cancelled. Start with a failing test. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

Added by BL-2218 (2026-11-29): `SignalRHubSession` leaves a stalled write queued ahead of the end behind only over a transport whose `ISignalRHubTransport.AppliesEndWriteDeadline` is true; it is false here, so the session still waits for such a write with no deadline. Making it true also means `WriteEndAsync` writes nothing once `endDeadline` has passed, and the answer's last chunk (`Surl.HttpServing`'s `Http1AnswerWriter`) must not be written over the stalled write either; check that.

## Acceptance criteria

- [ ] A test over the Server-Sent Events transport whose write never completes shows a session ended for a message past `--max-message` ends once one second has passed on a fake `TimeProvider`, and not before, with an exchange-log note that the deadline passed.
- [ ] A test shows a hub Close written in time sends the same bytes as before.
- [ ] The doc comments of `SignalRHubSession`, `SignalRSessionEnd` and `ISignalRHubTransport` and the library's `CLAUDE.md` say which transports apply the write deadline, as the code then has it.
- [ ] `dotnet build Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests -warnaserror` is clean and the library's fast tests pass.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
