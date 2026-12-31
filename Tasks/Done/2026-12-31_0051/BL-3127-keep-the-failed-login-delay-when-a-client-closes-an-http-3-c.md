---
id: BL-3127
title: Keep the failed-login delay when a client closes an HTTP/3 connection
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3127 — Keep the failed-login delay when a client closes an HTTP/3 connection

## Goal

Closing an HTTP/3 connection does not cut a failed login's refusal delay short.

## Context

A stream reset does not end the delay over HTTP/3, because `Surl.Http3` gives a request no token of its own. The token it does give is cancelled when the connection closes or fails (`Http3ConnectionServer.ServeAsync`), and `Http3StreamAnswerWriter` (HTTP server), `WebTransportConnectAuthentication` and `MasqueRequestJudge` hand it to `IHttpAuthenticationSession.JudgeAsync`. Over HTTP/1.1 and HTTP/2 a client leaving does not end the delay. Judge these logins with the exchange's token. `WebSocketLoginJudge` already does. Found by BL-3124 by reading the code.

## Acceptance criteria

- [x] For each of the three hosts, a test closes the connection while a login is being refused and shows the delay still runs, with a test-side timeout.
- [x] `Measure-CodeQuality.ps1` reports no failing member for each library changed.
- [x] The fast tests pass.

## Notes

- BL-3125 made `HttpRequestAnswerer` judge logins with the exchange's token, so the HTTP server's production code is already fixed; its HTTP/3 connection-close test, MASQUE and WebTransport remain.
- MASQUE and WebTransport now judge logins with the exchange's token, and a request of an ended connection goes no further. Fault-rule delays still end with their stream or connection.
- Tests: Http3LoginRefusalDelayTests (passed already, by BL-3125), WebTransportLoginRefusalDelayTests and MasqueLoginRefusalDelayTests (both failed before the fix).
- Coverage: 0 failing members for both changed libraries. A login still pending when a WebTransport server begins its shutdown drain is now cut at once, as in the other hosts.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Closing an HTTP/3 connection no longer cuts a failed login's refusal delay short in the HTTP server, WebTransport or MASQUE.
