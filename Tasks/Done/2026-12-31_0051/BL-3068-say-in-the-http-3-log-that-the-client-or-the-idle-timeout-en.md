---
id: BL-3068
title: Say in the HTTP/3 log that the client or the idle timeout ended the connection
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Quic.UnitTests, Protocols/Http/Surl.Http3.UnitLibrary, Protocols/Http/Surl.Http3.UnitTests]
requirement: NFR-002
created: 2026-12-28
completed: 2026-12-28
---
# BL-3068 — Say in the HTTP/3 log that the client or the idle timeout ended the connection

## Goal

A tester who reads the log of an HTTP/3 exchange learns that the client closed the connection, or that the QUIC idle timeout discarded it.

## Context

Found by BL-3065. `Http3ConnectionServer.EndAsync` (`Surl.Http3`) notes nothing when there is no connection error and the exchange is not cancelled: the client's `CONNECTION_CLOSE` and the idle timeout both just end the server. HTTP/2 notes "The client closed the HTTP/2 connection". `QuicApplicationConnection` does not say which of the two ended it.

## Acceptance criteria

- [x] A test shows that the client's close of an HTTP/3 connection is noted as such.
- [x] A test shows that a connection discarded by the QUIC idle timeout is noted as such.
- [x] No byte on the wire changes. Coverage of each library changed is 100% line and branch.

## Notes

- `QuicServerConnection.ClientClose` (the client's `CONNECTION_CLOSE`, its reason copied) and `IsDiscardedForIdleTimeout` say how a connection ended; `QuicApplicationConnection` passes both on. Both stay unset when surl closed it, the server stopped, or the handshake timeout ran out. surl reads no stateless reset.
- Notes: `The client closed the HTTP/3 connection with H3_NO_ERROR.`; `... with the error <name or 0x..>.`; `The client closed the QUIC connection with NO_ERROR.` or `... with transport error 0x...`; each with `, giving the reason "<escaped>"` when there is one, cut at 256 bytes; `The connection was idle past the QUIC idle timeout and was discarded without a close.`
- The reason is the peer's bytes, escaped as the SSH and Gopher log text escapes them (ADR-0006 section 3).
- The HTTP/3 server writes the note first whatever else ended the exchange, so it stands before a shutdown's or an error's note too. WebTransport and MASQUE serve with it and so log it; DNS over QUIC has its own server and is unchanged.
## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
- 2026-12-28: Doing -> Done. The HTTP/3 log says when the client's close or the QUIC idle timeout ended a connection.
