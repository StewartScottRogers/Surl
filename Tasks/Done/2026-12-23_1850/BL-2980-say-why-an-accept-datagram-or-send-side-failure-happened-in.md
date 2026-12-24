---
id: BL-2980
title: Say why an accept, datagram or send-side failure happened in the server log
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests, Foundation/Surl.Core.UnitLibrary, Foundation/Surl.Core.UnitTests]
requirement: none
created: 2026-12-23
completed: 2026-12-23
---
# BL-2980 — Say why an accept, datagram or send-side failure happened in the server log

## Goal

When a datagram, accept or send-side operation fails and the server log notes it, the note says why, not only what was being done.

## Context

Found in BL-2979. 9f521b640 (BL-2595) replaced platform text with fixed text in `IOException`s whose message is all the engine logs (`Exchange <id> ended because the protocol server threw IOException: <message>`, `Foundation/Surl.Core.UnitLibrary/ServingEngine.cs` near line 505), so the operating-system reason is lost: `Foundation/Surl.Networking.UnitLibrary/AcceptRace.cs:117`, `DemultiplexedDatagramFlow.cs:103`, `:179` and `:220`, `DatagramDemultiplexer.cs:131`, `StreamConnection.cs:237`. The data-connection, origin and TLS-client exceptions BL-2595 also changed are noted by their `Failure` value or caught without their text, so they lost nothing. Keep the messages fixed (NFR-019, ADR-0207) and give the log the cause, as ADR-0207 Amendment 5 does for TLS handshakes.

## Acceptance criteria

- [x] Each listed failure that reaches the server log names its cause there, shown by a unit test that fails without the fix.
- [x] No exception message a protocol server can read holds operating-system text, and `PeerDisclosureSourceScanTests` passes with no `KnownHits` row added.
- [x] Coverage of each changed library stays at 100%.

## Notes

Done in Surl.Core alone (ADR-0207, Amendment 6): the transports' messages and InnerException are unchanged, and `LoggedFailure.Describe` writes the innermost cause to the operator's log. Notes are made where the engine accepts and in the recording wrappers, so a server that catches the failure does not lose the cause. Networking was not changed. Outside `touches`: one row in `PeerDisclosureExceptionTextSites` (Abstractions.UnitTests), ADR-0207 and ADR-0033. Surl.Core.UnitLibrary measured 100% line, 100% branch, 0 failing members.

## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
- 2026-12-23: Doing -> Backlog. Stopped for a reboot before any file was changed
- 2026-12-23: Backlog -> Doing.
- 2026-12-23: Doing -> Done. The server log now says why an accept, datagram or half-close failed; exception messages stay fixed.
