---
id: BL-2938
title: Correct the MASQUE documents and XML summaries that still say HTTP/3 only
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/CLAUDE.md, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/IMasqueTunnelStream.cs, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/MasqueUdpTunnel.cs, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/MasqueIpTunnel.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/MasqueTunnelEvent.cs, Application/Surl.Api/CLAUDE.md, Documentation/Planning/Decisions/ADR-0216-the-masque-proxy.md, Documentation/Product/Requirements.md]
requirement: FR-091
created: 2026-12-17
completed: 2026-12-17
---
# BL-2938 — Correct the MASQUE documents and XML summaries that still say HTTP/3 only

## Goal

Every MASQUE document and XML summary says that the proxy serves HTTP/3 over QUIC and an HTTP/1.1 Upgrade over TLS on TCP, and none tracks work by task number.

## Context

BL-2914 added the TCP path (`MasqueUpgradeProtocolServer`, `MasqueUpgradeExchange`, `Http1MasqueTunnelStream`) in `Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary`; ADR-0216 Amendment 1 records it. Several documents were not updated. Verified against the code on 2026-12-17:
- `Surl.Extended.Protocol.Masque.UnitLibrary/CLAUDE.md`: line 3 says "over HTTP/3"; lines 9-10 list three allowed references where the csproj has five (Abstractions, Http3, HttpMessage, Quic, TunnelIp; read the csproj and `ProtocolIsolationTests` for the true list); it never names the three Upgrade types; line ~76 describes the fault text only as `H3_REQUEST_REJECTED` and CONNECT (on the Upgrade path the faulted connection is aborted and the request is a GET; read `MasqueUpgradeExchange` for the exact behaviour); it carries "(BL-n)" and "until BL-n" wording and descriptive material that belongs in a README.md beside it.
- `Application/Surl.Api/CLAUDE.md` lines ~274-279: the masque URL binds TCP as well as UDP, and "a `MasqueTunnelEvent` needs a QUIC client" is wrong because a TLS-over-TCP Upgrade client also produces them.
- XML docs: `IMasqueTunnelStream` ("`Http3MasqueTunnelStream` is the real one": there are two, `Http1MasqueTunnelStream` too); `MasqueTunnelEvent` (`Refused` and `ExchangeId` speak only of CONNECT); `MasqueUdpTunnel.cs` ~line 52 and `MasqueIpTunnel.cs` ~line 79 ("the caller closes the stream").
- `ADR-0216` title and Status block say HTTP/3 only; "will hold ... built by BL-2708" (~line 43) and "until BL-2800" (~line 291) describe built work as future.
- `Documentation/Product/Requirements.md` FR-091 says "over HTTP/3" only.
No behaviour changes; ADR edits go in Amendment 1 or a new Amendment 2, marked "Decided by Claude under Stewart's delegation".

## Acceptance criteria

- [x] The Masque `CLAUDE.md` says HTTP/3 and the TCP Upgrade path, lists the real project references, names `MasqueUpgradeProtocolServer`, `MasqueUpgradeExchange` and `Http1MasqueTunnelStream`, and its faults section states what each path does; no "BL-" tracking text remains in the file.
- [x] A new `README.md` in the Masque library folder holds the descriptive material moved out of `CLAUDE.md` (what each tunnel kind does, options), in present tense.
- [x] `Surl.Api/CLAUDE.md` says the masque URL binds UDP and TCP and that either a QUIC or a TLS-over-TCP client produces `MasqueTunnelEvent`.
- [x] The five XML summaries named above are true of both stream implementations and both transports.
- [x] ADR-0216's title, Status and the two future-tense passages are corrected or superseded by a marked amendment; FR-091 names both transports.
- [x] `dotnet build -warnaserror` of the Masque library, `Surl.Protocol.Abstractions.UnitLibrary` and `Surl.Api` is clean.

## Notes

BL-2940 (rename) depends on this task because both edit the Masque `CLAUDE.md` and ADR-0216.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Doing -> Done. MASQUE documents and XML summaries now name HTTP/3 and the HTTP/1.1 Upgrade; README.md added
