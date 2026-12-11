---
id: BL-2733
title: Forward ODoH queries as a proxy to a target
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2732]
touches: [Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2733 — Forward ODoH queries as a proxy to a target

## Goal

With ADR-0222's opt-in, a `POST` of `application/oblivious-dns-message` to the proxy path with `targethost` and `targetpath` query parameters is forwarded to that target over the outbound seam. The client's identifying headers are not passed on, and the target's answer is relayed back.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 15. ADR-0222 (BL-2730) decides which targets the proxy may reach and its outbound seam (`IOriginConnector`, so tests use `InMemoryOriginConnector`). BL-2732 built the target, which the tests use as the far end through the in-memory connector.

Oracle: specification (ADR-0083, ADR-0210): RFC 9230 section 4.3 (proxy: `targethost` and `targetpath`, no forwarding of client identity, error answers when the target is unreachable or the request is malformed).

## Acceptance criteria

- [ ] A query sent to the proxy reaches the in-memory target, and its sealed answer comes back unchanged (a test).
- [ ] The forwarded request carries only the fields RFC 9230 section 4.3 allows, so the client's `User-Agent`, cookies and address are absent (a test).
- [ ] A target outside what ADR-0222 allows, a missing `targethost`, and an unreachable target each get the RFC's status (tests).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
