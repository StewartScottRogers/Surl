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
completed:
---
# BL-3068 — Say in the HTTP/3 log that the client or the idle timeout ended the connection

## Goal

A tester who reads the log of an HTTP/3 exchange learns that the client closed the connection, or that the QUIC idle timeout discarded it.

## Context

Found by BL-3065. `Http3ConnectionServer.EndAsync` (`Surl.Http3`) notes nothing when there is no connection error and the exchange is not cancelled: the client's `CONNECTION_CLOSE` and the idle timeout both just end the server. HTTP/2 notes "The client closed the HTTP/2 connection". `QuicApplicationConnection` does not say which of the two ended it.

## Acceptance criteria

- [ ] A test shows that the client's close of an HTTP/3 connection is noted as such.
- [ ] A test shows that a connection discarded by the QUIC idle timeout is noted as such.
- [ ] No byte on the wire changes. Coverage of each library changed is 100% line and branch.

## Notes

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
