---
id: BL-3191
title: Read the PROXY protocol header on FTP passive data connections and keep the real peer for data checks
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3121]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/ExchangeContext.cs, Foundation/Surl.Core.UnitLibrary/ServingEngine.cs, Foundation/Surl.Core.UnitLibrary/ExchangeDataConnections.cs, Foundation/Surl.Core.UnitLibrary/ExchangePassiveDataListener.cs, Foundation/Surl.Core.UnitLibrary/CLAUDE.md, Foundation/Surl.Core.UnitTests/ServingEngineTests.ProxyProtocolData.cs, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/FtpDataConnections.cs, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3191 — Read the PROXY protocol header on FTP passive data connections and keep the real peer for data checks

## Goal

With the PROXY protocol setting on, an FTP transfer through a passive or active data connection works and its checks use the real peer.

## Context

Part of BL-3088; ADR-0239 sections 2 to 5. curl 8.21.0 sends the header first on a passive data connection too (an
upload arrived as `PROXY TCP4 ... \r\nabc\r\n`), none on an active one. FTPS data connections were not measured:
measure them first. `FtpDataConnections` passes `controlConnection.RemoteEndPoint` to the data opener and checks
`PORT`/`EPRT` against it; once that is the claimed address it must use a new `ExchangeContext.TransportRemoteEndPoint`,
or a claimed address makes `surl` dial a third party. BL-3098 waits for this.

## Acceptance criteria

- [x] `ExchangeContext.TransportRemoteEndPoint` is the real peer, equal to `RemoteEndPoint` without a header.
- [x] With the setting on, a passive data connection's header is read before data TLS and its server sees only the bytes after it; a missing or bad one closes the connection and is answered `425`, with a note in the log.
- [x] With a claimed address that differs from the real peer, the passive peer check and the `PORT`/`EPRT` check use the real peer, and `PORT` naming the claimed address is refused, each shown by a test.
- [x] With the setting off every existing FTP and serving engine test passes unchanged.
- [x] `Measure-CodeQuality.ps1` reports no failing member in the libraries changed, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- Measured with the pinned Git for Windows curl 8.21.0 (`Record-CurlExchange.ps1 -Ftp -FtpProxyProtocol`, new): over `ftps://` and `--ssl-reqd`, upload and download, the header goes in the clear on the passive data connection before the TLS handshake (added to ADR-0239).
- `ExchangeDataConnections` reads it for passive connections only, on one clock with the accept; a refusal is a `DataConnectionException` (`Refused`, or `TimedOut`), answered `425`.
- `FtpDataConnections.RealPeer` is `TransportRemoteEndPoint` when it differs from the context's `RemoteEndPoint`, else the control connection's own.
- No event writer changed: `ExchangeContext` is not an event.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Passive FTP and FTPS data connections read the PROXY protocol header, and FTP data checks use the real peer.
