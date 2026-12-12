---
id: BL-2679
title: Serve an OHTTP gateway on the HTTP server that answers inner requests from the same instance
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2678]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2679 — Serve an OHTTP gateway on the HTTP server that answers inner requests from the same instance

## Goal

Given a gateway, the HTTP server does three things:
- serves its key configuration where ADR-0215 says;
- answers `POST` of `message/ohttp-req` at the gateway path by opening it and answering the inner request through the same instance's request answering (files, routes, logins and faults apply);
- returns the result sealed as `message/ohttp-res`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 5. ADR-0215 (BL-2675) is the design. BL-2678 built the encapsulation.

Stand-in: the inner request appears on the event stream as ADR-0215 decides, so a test can see what the target received without seeing the client.

Oracle: specification (ADR-0210): RFC 9458 sections 5 and 6 (the gateway's answers, `422`-like failures as section 5.2 says, the media types), and section 4.6's response rules.

## Acceptance criteria

- [x] `GET` of the key configuration answers `application/ohttp-keys` with the gateway's configuration (a test).
- [x] An encapsulated `GET /hello.txt`, sealed with a test client built from `Surl.ObliviousHttp`, is answered with an encapsulated `200` holding the file (a test).
- [x] An encapsulated request for a path a route scripts gets the route's answer, and one needing a login without one gets `401`, inside the encapsulation (tests).
- [x] The inner request's method, authority, path and status appear as one `ObliviousRequestEvent` carrying the outer exchange's id, and no key, nonce or field value is in any event (tests); the event reaches `Surl.Api`, `Surl.Mcp` and the control endpoint as ADR-0171 requires.
- [x] A request that does not open is answered as RFC 9458 section 5.2 says, and its text never echoes key material (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage.

## Notes

Built: `ObliviousGatewayEndpoint` + `ObliviousGatewayHandler` (outermost handler, so the outer POST is anonymous and the inner request meets the whole chain) + `HttpRequestAnswerer.Oblivious.cs` + `ObliviousInnerExchange`; carried by `HttpProtocolServer.ObliviousGateway` and `Http3ProtocolServer.ObliviousGateway` (no option turns it on yet: BL-2681). `ObliviousRequestEvent` is in Surl.Protocol.Abstractions with its reach (ADR-0171). Deviations are in ADR-0215 Amendment 1 (`InnerScheme`; RFC 9540's well-known path read and confirmed; inner `Expect: 100-continue` is an encapsulated 417). Malformed Binary HTTP is a plain 400 as ADR-0215 says, though RFC 9458 section 5.2 wants it sealed: filed BL-2874. Coverage measured: Surl.Protocol.Http.UnitLibrary 100/100, Surl.Protocol.Abstractions.UnitLibrary, Surl.Control.UnitLibrary, Surl.Mcp.UnitLibrary and Surl.Api 100/100, CA1502 and CRAP within limits. Also fixed the Privacy Pass flaky test (own commit).

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0215 decisions 2, 3 and 6: key configuration on GET of the gateway path and GET /.well-known/ohttp-gateway (RFC 9540's text is read first and the path corrected here if it differs); statuses 415, 422, 400, 413 outside the seal, never echoing key material; the inner authority and scheme are not checked; adds ObliviousRequestEvent(ExchangeId, Scheme, Method, Authority, Path, Status) to Surl.Protocol.Abstractions with ADR-0171's reach, published after the inner answer; no store.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. The HTTP server serves an OHTTP gateway (key configuration, sealed requests answered by the same instance, ObliviousRequestEvent) over HTTP/1.1, HTTP/2 and HTTP/3; no option turns it on yet (BL-2681)
