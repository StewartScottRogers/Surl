---
id: BL-2192
title: Bound the write of every HTTP proxy limit refusal by one second
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.HttpProxy.UnitLibrary, Protocols/Http/Surl.Protocol.HttpProxy.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2192 — Bound the write of every HTTP proxy limit refusal by one second

## Goal

Every limit refusal the HTTP proxy writes itself (408, 431, 413, 504) is given up on one second after the violation, with its completion of writes, and the connection then closes without an abort. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Found while working BL-2143 (2026-11-28), by reading the code; nothing was run. In `Protocols/Http/Surl.Protocol.HttpProxy.UnitLibrary/HttpProxyExchange.cs`, `AnswerAsync` and `WriteAnswerAsync` write and complete under the exchange's token (`Cancellation`). Limit answers are ADR-0088 decision 7's. Check `HttpProxyExchange.Http2.cs` for its own limit answers too. The deadline (ADR-0006 section 5 and amendment 3) runs on `context.TimeProvider` from the violation and covers bytes queued ahead, the refusal and the completion of writes (cut the wait off too: a TLS close_notify takes no token). Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows a 431 ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] Tests show the same for the 408, 413 and 504 answers the proxy writes for a limit.
- [x] The existing refusal tests still send the same bytes and close or keep the connection as before.
- [x] `dotnet build Protocols/Http/Surl.Protocol.HttpProxy.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Failing test first: `LimitAnswerWriteDeadlineTests` failed 15 of 18 on the unchanged production code, so the code changed.
- HTTP/1.1: `HttpProxyExchange.AnswerAsync` writes a limit's answer through `LimitAnswerWriteDeadline`, which cuts off
  the wait too, so a completion of writes that takes no token is given up. A 504 that would keep the connection closes
  it when given up.
- HTTP/2: the 413 and 504 are written by `Http2ProxyStreamHandler`, not `HttpProxyExchange.Http2.cs` (whose head
  timeout writes nothing). `Http2RequestStream`'s writes take no token, so a missed deadline cancels the connection's
  own token and `NoWritesOnceAbandonedConnection` refuses every later write: the whole connection closes at the
  deadline, other streams cut off, no `GOAWAY`. Why: the task and ADR-0006 section 5 say the connection then closes
  without an abort, a stalled frame write blocks every stream, and a `GOAWAY` after it would wait a second more or
  follow a cut frame. A client that grants no flow-control window for the refusal is closed the same way. Kept inside
  this library because BL-2191 held `Surl.Http2`.
- A fault rule's chosen 408, 413, 431 or 504 is not a limit's answer and keeps no deadline.
- No ADR: this applies ADR-0006 section 5 and amendment 3 as the task states them, and BL-2187 held
  `Documentation/Planning/Decisions`.
- No byte surl sends changed, so no upstream curl measurement was needed.
- Filed BL-2206: the HTTP server's own HTTP/2 stream refusals have no write deadline (found by reading).
- Verified 2026-11-28: solution build 0 warnings, `dotnet format --verify-no-changes` clean, fast tests 31176 passed,
  0 failed, 3 skipped; `Surl.Protocol.HttpProxy.UnitLibrary` 100% line and branch, 0 failing members.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. The HTTP proxy gives up a 408, 431, 413 or 504 limit answer one second after the violation, over HTTP/1.1 and HTTP/2, and closes without an abort
