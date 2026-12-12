---
id: BL-2861
title: Refuse streams that arrive for a WebTransport session that has just ended in Surl.Http3
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Http3.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2861 — Refuse streams that arrive for a WebTransport session that has just ended in Surl.Http3

## Goal

A WebTransport stream that names a session in the moment between its handler returning and `Http3ExtendedConnect` forgetting the session is refused with `WT_SESSION_GONE` (or reset), never left queued on a session nobody reads.

## Context

Found by BL-2849 (2026-12-11), which fixed the test that sometimes failed (`WebTransportSessionDirectoryTests.ServeStreamAsync_StreamNamingAnEndedSession_IsResetWithSessionGone`) by polling, but left the production gap alone because it was outside that task's `touches`.

- The WebTransport handler (`Surl.Extended.Protocol.WebTransport.UnitLibrary`) marks the session ended inside its `finally`.
- `Http3ExtendedConnect.ServeAsync` (`Protocols/Http/Surl.Http3.UnitLibrary/Http3ExtendedConnect.cs`) removes the session from its table only after the handler returns; `Http3ExtendedConnectSession.cs` holds the per-session stream queue.
- A stream routed to the session in that window is enqueued and never read and never refused: the peer waits until its own timeout. Under load, BL-2849's probes showed several streams are often needed before one is refused, so the window is real.
- Judged by the WebTransport over HTTP/3 draft (ADR-0083: extended server, specification is the oracle): a stream for a session that no longer exists is reset with `WT_SESSION_GONE` (or `H3_..._SESSION_GONE` as the draft the library follows names it; check the draft text and say which version).

Likely fix: close the session's stream queue (mark it ended so later enqueues fail and refuse the stream) before or as the handler returns, and drain any stream already queued but unread with the same refusal. Keep it inside `Surl.Http3`; no protocol server references another.

## Acceptance criteria

- [x] A unit test in `Surl.Http3.UnitTests`, driven without timing guesses (no `Task.Delay` used as a wait), delivers a stream for a session after its handler has returned but before it is removed from the table, and asserts the stream is refused with the session-gone code.
- [x] A stream queued on a session but not yet read when the session ends is refused the same way, by a test.
- [x] `WebTransportSessionDirectoryTests.ServeStreamAsync_StreamNamingAnEndedSession_IsResetWithSessionGone` passes with its first probe refused (its polling may stay).
- [x] `Surl.Http3.UnitLibrary` measures 100% line and branch coverage with `Measure-CodeQuality.ps1`, CA1502 at most 10.
- [x] The library's `CLAUDE.md` or doc comments say what happens to a stream for an ended session.

## Notes

Draft: draft-ietf-webtrans-http3-16 section 6 (Session Termination: WT_SESSION_GONE). Fix: Http3ExtendedConnect removes and ends the session in one step under its gate; Http3ExtendedConnectSession.End() now drains streams queued but unaccepted, and they go to the handler's ServeStreamWithoutSessionAsync (WebTransport resets them WT_SESSION_GONE); HandOverAsync looks up and queues under the same gate, so no stream can land on an ended session. Tests: Http3ExtendedConnectSessionTests (queued-at-return refused, refusal throwing logged, handler throwing with and without a queued stream). Coverage measured: Surl.Http3.UnitLibrary 100% line, 100% branch, 0 failing members (CA1502/CRAP).

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Streams queued on a WebTransport session when its handler returns are now refused via ServeStreamWithoutSessionAsync (WT_SESSION_GONE, draft-16 s6); Surl.Http3 100% line/branch
