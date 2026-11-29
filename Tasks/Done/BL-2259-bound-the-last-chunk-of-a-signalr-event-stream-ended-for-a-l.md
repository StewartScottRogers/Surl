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
completed: 2026-11-29
---
# BL-2259 — Bound the last chunk of a SignalR event stream ended for a limit by one second

## Goal

A SignalR Server-Sent Events session ended for a limit also gives up on the response's last chunk and the completion of writes one second after the end is decided. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2225 (2026-11-29), by reading the code; nothing was run. BL-2225 bounds the hub Close and the work queued ahead of it (`SignalRServerSentEventsTransport`). When the end completes in time - with a hub Close, or with none, as a handshake timeout has - `Surl.HttpServing`'s `Http1AnswerWriter.StreamAsync` then writes the last chunk, and for a closing connection completes the writes, under the exchange's token alone, so a client that stops reading at that point holds the exchange until `--idle-timeout` or `--max-time`. The deadline must apply to that one streamed answer only: a later request on a kept connection must not be bounded by it. A farewell is not affected: its last chunk rides the already-cancelled token. ADR-0006 section 5 and amendment 3. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test over the Server-Sent Events transport where the hub Close is written and the last chunk never completes shows the exchange ending once one second has passed on a fake `TimeProvider` from the violation, and not before, with an exchange-log note and no abort.
- [x] A test shows a limit's end written in time sends the same bytes as before and keeps the connection when the request asked to keep it.
- [x] The library's `CLAUDE.md` and the doc comments of `SignalRServerSentEventsTransport` and `SignalRHubSession` say what the deadline now covers.
- [x] `dotnet build` is clean and the fast tests of the touched projects pass.

## Notes

- Design (Claude, 2026-11-29): `HttpAnswerBody.Streamed` has an `EndWriteDueAt` (default none), asked once the
  producer completes; `Http1AnswerWriter` writes the last chunk and the completion of writes by that instant on the
  exchange's clock. `SignalRHubSession.LimitEndWriteDueAt` is set only for an end `AtLimit()`, so a farewell and
  every other end are unchanged. `HttpAnswer.AsksForWriteDeadline` was not usable: its second starts when the answer
  is first written, which would bound the whole event stream. An instant, not a token: the session is disposed before
  the writer ends the response.
- No new ADR: ADR-0006 section 5 and amendment 3 already put the whole of a limit's end, completion of writes
  included, within the second; no ADR said the last chunk was outside it.
- Tests: `SignalRHttpTransportsTests` (the last chunk stalls, with and without a write that heeds its token; the
  completion of writes stalls; a handshake timeout; a limit end in time on a kept connection, then a later request
  past the second) and `Http1StreamedAnswerEndDeadlineTests`.
- Pipeline: planned, tested and implemented in the session (two projects, small change); `code-reviewer` reviewed
  it (one stale doc comment and one far-future instant that threw, both fixed). No conformance stage: no byte
  changed and upstream curl has no SignalR.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. A SignalR Server-Sent Events session ended for a limit gives up on the response's last chunk and completion of writes one second after the end is decided
