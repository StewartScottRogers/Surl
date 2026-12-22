---
id: BL-2733
title: Forward ODoH queries as a proxy to a target
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2732, BL-2805]
touches: [Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2733 — Forward ODoH queries as a proxy to a target

## Goal

With ADR-0222's opt-in, a `POST` of `application/oblivious-dns-message` to the proxy path with `targethost` and `targetpath` query parameters is forwarded to that target over the outbound TLS seam (`IOriginTlsConnector`, BL-2805; the hop is `https` as RFC 9230 4.1 requires). The client's identifying headers are not passed on, and the target's answer is relayed back.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 15. ADR-0222 (BL-2730) decides which targets the proxy may reach and its outbound seam (`IOriginConnector`, so tests use `InMemoryOriginConnector`). BL-2732 built the target, which the tests use as the far end through the in-memory connector.

Oracle: specification (ADR-0083, ADR-0210): RFC 9230 section 4.3 (proxy: `targethost` and `targetpath`, no forwarding of client identity, error answers when the target is unreachable or the request is malformed).

## Acceptance criteria

- [x] A query sent to the proxy reaches the in-memory target, and its sealed answer comes back unchanged (a test).
- [x] The forwarded request carries only the fields RFC 9230 section 4.3 allows, so the client's `User-Agent`, cookies and address are absent (a test).
- [x] The proxy is at `/odoh-proxy`; a target the allowed-origin rule refuses is `403`, a missing, repeated or malformed `targethost` or `targetpath` `400`, another method `405`, another media type `415`, an unreachable target `502` and a timeout `504`, each with `Proxy-Status` as ADR-0222 decision 4 lists (tests).
- [x] The target's status and body come back unchanged with `Proxy-Status: surl; received-status=<n>`, and the proxy's `ObliviousDnsEvent` (role `proxy`) holds the target host and path and no name (a test).
- [x] Certificate verification is on, and the insecure member trusts any certificate (tests on the in-memory seam).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Built as ObliviousDohProxy (relay over IOriginTlsConnector), ObliviousDohProxyTarget (targethost/targetpath), ObliviousDohTargetReply (reads the target's HTTP/1.1 answer) and DnsOverHttpsHandler.ObliviousProxy.cs. Reach is decided by the connector's AllowedOriginRule, so NotAllowed is 403; the proxy holds no rule of its own. 405 and 415 carry no Proxy-Status (ADR-0222 lists it for the 400/413, 403, 502 and 504 answers). Measured 2026-12-11: Surl.Extended.Protocol.DnsQuery.UnitLibrary line 100, branch 100, 0 failing, worst CRAP 10. Composition (the --odoh-proxy option) is BL-2734's.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0222 decided: proxy at /odoh-proxy, https hop through the new IOriginTlsConnector (BL-2805, now a dependency; IOriginConnector is plain only), loopback targets unless --proxy-allow-origin, Proxy-Status answers. Criteria adjusted.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Built the proxy; criteria ticked after measuring coverage.
- 2026-12-11: Doing -> Done. ODoH proxy at /odoh-proxy forwards sealed queries over the TLS seam with only RFC 9230 4.5 fields and relays the target's answer; DnsQuery library at 100% line and branch
