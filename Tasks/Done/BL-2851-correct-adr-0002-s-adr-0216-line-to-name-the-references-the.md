---
id: BL-2851
title: Correct ADR-0002's ADR-0216 line to name the references the MASQUE server's project holds
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0002-mirror-the-curl-ports-project-map.md]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2851 — Correct ADR-0002's ADR-0216 line to name the references the MASQUE server's project holds

## Goal

The "Amended: decision 3's table by ADR-0216" line in `Documentation/Planning/Decisions/ADR-0002-mirror-the-curl-ports-project-map.md` is true of the code: it names the references `Surl.Extended.Protocol.Masque.UnitLibrary.csproj` holds now, and says when `Surl.TunnelIp` joins.

## Context

- ADR-0002 already has the ADR-0216 line (in the header's list of "Amended" lines, between the ADR-0219 and ADR-0222 lines). It says the server "references `Surl.Protocol.Abstractions.UnitLibrary`, `Surl.Http3.UnitLibrary`, `Surl.Quic.UnitLibrary` and `Surl.TunnelIp.UnitLibrary` (packet codecs only), and `ProtocolIsolationTests` allows exactly those".
- The project file (`Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/Surl.Extended.Protocol.Masque.UnitLibrary.csproj`) references only Abstractions, Http3 and Quic, as BL-2688 (Done) left it. BL-2688's Notes say `Surl.TunnelIp` joins with BL-2689 (CONNECT-IP, Backlog). `ProtocolIsolationTests.ProtocolServers_IncludeTheMasqueServer_ReferencingOnlyAbstractionsHttp3QuicAndTunnelIp` allows the four and requires none of them.
- ADR-0002 decision 3's table lists horizontal libraries only, not protocol servers (see the ADR-0088 line's 2026-11-27 correction). So the MASQUE server gets no table row, and none is added.
- If BL-2689 is Done when this task runs and the project references `Surl.TunnelIp`, the line is already true. Then add only "BL-2689 adds the `Surl.TunnelIp` reference" and nothing else.
- A docs task: no `.cs` or project file changes.

## Acceptance criteria

- [x] The ADR-0216 line in ADR-0002 names exactly the project references the Masque `.csproj` holds when the task runs. If `Surl.TunnelIp` is not one of them, it says that BL-2689 adds it for CONNECT-IP's packet codecs.
- [x] The line says `ProtocolIsolationTests` allows Abstractions, Http3, Quic and TunnelIp, naming the test `ProtocolServers_IncludeTheMasqueServer_ReferencingOnlyAbstractionsHttp3QuicAndTunnelIp`.
- [x] No other line of ADR-0002 changes, and decision 3's table gains no row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. ADR-0002's ADR-0216 line now names the four references the Masque csproj holds and the isolation test
