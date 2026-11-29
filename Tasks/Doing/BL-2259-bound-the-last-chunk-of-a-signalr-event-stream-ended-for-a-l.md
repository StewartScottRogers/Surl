---
id: BL-2259
title: Bound the last chunk of a SignalR event stream ended for a limit by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2225]
touches: [Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests, Protocols/Http/Surl.HttpServing.UnitLibrary, Protocols/Http/Surl.HttpServing.UnitTests]
requirement: NFR-017
created: 2026-11-29
completed:
---
# BL-2259 — Bound the last chunk of a SignalR event stream ended for a limit by one second

## Goal

A SignalR Server-Sent Events session ended for a limit also gives up on the response's last chunk and the completion of writes one second after the end is decided. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2225 (2026-11-29), by reading the code; nothing was run. BL-2225 bounds the hub Close and the work queued ahead of it (`SignalRServerSentEventsTransport`). When the end completes in time - with a hub Close, or with none, as a handshake timeout has - `Surl.HttpServing`'s `Http1AnswerWriter.StreamAsync` then writes the last chunk, and for a closing connection completes the writes, under the exchange's token alone, so a client that stops reading at that point holds the exchange until `--idle-timeout` or `--max-time`. The deadline must apply to that one streamed answer only: a later request on a kept connection must not be bounded by it. A farewell is not affected: its last chunk rides the already-cancelled token. ADR-0006 section 5 and amendment 3. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] A test over the Server-Sent Events transport where the hub Close is written and the last chunk never completes shows the exchange ending once one second has passed on a fake `TimeProvider` from the violation, and not before, with an exchange-log note and no abort.
- [ ] A test shows a limit's end written in time sends the same bytes as before and keeps the connection when the request asked to keep it.
- [ ] The library's `CLAUDE.md` and the doc comments of `SignalRServerSentEventsTransport` and `SignalRHubSession` say what the deadline now covers.
- [ ] `dotnet build` is clean and the fast tests of the touched projects pass.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
