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
completed:
---
# BL-3069 — Log why surl closed a QUIC connection the client broke a rule on

## Goal

A tester whose client breaks a rule of QUIC or TLS reads in surl's log which rule, not only that the connection ended.

## Context

Found by BL-3068. `QuicServerConnection` closes the connection itself on a `QuicTransportException` or a TLS alert. The exception's text names the fault and the RFC section, but only the error code goes on the wire and the text is lost: the HTTP/3 server notes nothing.

## Acceptance criteria

- [ ] When surl closes a QUIC connection for a transport error, the HTTP/3 log gives the reason, the error code and that surl closed it. A test shows it for a violation after the handshake.
- [ ] The same for a TLS alert, naming the alert, as far as an exchange exists to log to. The Notes say what a tester sees when the handshake fails before there is one, and whether that needs a task.
- [ ] A client's own words never reach the log unescaped, and no secret does.
- [ ] No byte on the wire changes. Coverage of each library changed is 100% line and branch.

## Notes

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
