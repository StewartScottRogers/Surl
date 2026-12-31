---
id: BL-3097
title: End a fault rule's delay on a DNS over HTTPS HTTP/2 stream when the client resets it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3097 — End a fault rule's delay on a DNS over HTTPS HTTP/2 stream when the client resets it

## Goal

End a fault rule's delay on a DNS over HTTPS HTTP/2 stream when the client resets it.

## Context

`DnsOverHttpsHandler.AnswerOverHttpAsync` asks `DnsQueryFaults.FindAsync` with the connection's `ExchangeContext`, not the token `ServeStreamAsync` is given, so a delay is held after the client resets the stream. Found by BL-3093, which fixed the HTTPS proxy. A login delay already being served stays with the exchange.

## Acceptance criteria

- [x] A test resets a delayed stream and sees its handler end, with a test-side timeout.
- [x] The failed-login delay is unchanged.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.DnsQuery.UnitLibrary` reports no failing member.
- [x] The fast tests pass.

## Notes

`ServeStreamAsync`'s token now reaches `DnsQueryFaults.FindAsync` (GET, POST and Oblivious DoH) as `exchange with { CancellationToken = ... }`, as BL-3093 did. HTTP/1.1 passes the exchange's own token, so it behaves as before. `JudgeAsync` is untouched. 717 project tests pass; Measure-CodeQuality reports 0 failing members.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. A fault rule's delay on a DNS over HTTPS HTTP/2 stream now ends when the client resets the stream.
