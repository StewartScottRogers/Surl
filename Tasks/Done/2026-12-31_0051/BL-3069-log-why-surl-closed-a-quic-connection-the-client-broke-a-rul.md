---
id: BL-3069
title: Log why surl closed a QUIC connection the client broke a rule on
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Quic.UnitTests, Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Http3.UnitTests]
requirement: NFR-002
created: 2026-12-28
completed: 2026-12-28
---
# BL-3069 — Log why surl closed a QUIC connection the client broke a rule on

## Goal

A tester whose client breaks a rule of QUIC or TLS reads in surl's log which rule, not only that the connection ended.

## Context

Found by BL-3068. `QuicServerConnection` closes the connection itself on a `QuicTransportException` or a TLS alert. The exception's text names the fault and the RFC section, but only the error code goes on the wire and the text is lost: the HTTP/3 server notes nothing.

## Acceptance criteria

- [x] When surl closes a QUIC connection for a transport error, the HTTP/3 log gives the reason, the error code and that surl closed it. A test shows it for a violation after the handshake.
- [x] The same for a TLS alert, naming the alert, as far as an exchange exists to log to. The Notes say what a tester sees when the handshake fails before there is one, and whether that needs a task.
- [x] A client's own words never reach the log unescaped, and no secret does.
- [x] No byte on the wire changes. Coverage of each library changed is 100% line and branch.

## Notes

- The HTTP/3 log now says, for a close surl made because the client broke a rule:
  `surl closed the QUIC connection with transport error 0xa (ProtocolViolation): <the rule>.`
  or, for TLS, `surl closed the QUIC connection on the TLS alert UnexpectedMessage (10), transport error 0x10a: <the rule>.`
  The rule is the exception's text, escaped as a client's reason phrase is. It is never sent.
- When the handshake fails, the HTTP/3 server never starts, so it notes nothing (a client with no
  certificate where one is required, or without ALPN `h3`). From the engine's code, not from a run of
  surl: the log holds `Exchange N opened: ...`, the bytes, and `Exchange N ended; closing the flow.`,
  with no reason. It needs a task: `Surl.Protocol.Http`'s `Http3ProtocolServer` (outside this task's
  `touches`) must get the connection's `ViolationClose` from `QuicDatagramFlowServer` and note it.
- Before the fix both new HTTP/3 tests failed (30 s timeout, no note) against the unchanged server.
## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
- 2026-12-28: Doing -> Done. surl's close for a broken QUIC or TLS rule is noted in the HTTP/3 log; a failed handshake still is not (see Notes)
