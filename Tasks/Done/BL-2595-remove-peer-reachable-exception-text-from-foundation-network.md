---
id: BL-2595
title: Remove peer-reachable exception text from Foundation networking and content rethrows (PeerDisclosureSourceScan KnownHits)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2577]
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Content.UnitLibrary]
requirement: none
created: 2026-12-10
completed: 2026-12-11
---
# BL-2595 — Remove peer-reachable exception text from Foundation networking and content rethrows (PeerDisclosureSourceScan KnownHits)

## Goal

None of the listed files can put exception text, an exception type or a stack trace into a byte sent to a peer, and the matching `KnownHits` rows of `PeerDisclosureSourceScanTests` are gone.

## Context

BL-2577 (ADR-0207 layer 1, NFR-019) found catch-variable uses of Message, GetType() and the like in: ObjectMetadataIndex, AcceptRace, ClientTrustAnchorFileLoader, DatagramDemultiplexer, DemultiplexedDatagramFlow, ServerTlsHandshake, SocketDataConnectionOpener, SocketOriginConnector, SocketPassiveDataListener, StreamConnection and TlsClientConnector (the rows of `KnownHits` under `Foundation/`). Each is either a real peer-bound write (fix: send a fixed surl-authored text and log the exception to the operator through the IExchangeLog) or goes only to the operator, such as a startup load error or a rethrow (fix: keep the text out of the scanned form, for example by wrapping with a fixed message, or by routing it through the log). The scan has no semantic model, so a hit on surl's own exception type, whose message surl wrote, is still resolved by one of those two rewrites. See `Foundation/Surl.Protocol.Abstractions.UnitTests/PeerDisclosureSourceScanTests.cs`.

## Acceptance criteria

- [x] Each of the files above is decided: no peer-bound write holds exception text, type or stack trace, shown by a test in the library's .UnitTests that plants an exception message and checks the bytes the peer receives.
- [x] The rows of KnownHits naming this task are removed and PeerDisclosureSourceScanTests passes.
- [x] `dotnet build -warnaserror` is clean and the library's fast tests pass, coverage unchanged at 100%.

## Notes

Every site now throws fixed text with the cause as InnerException (ADR-0207 Amendment 2); two type tests moved into helpers. Measure-CodeQuality: Networking, Content and Protocol.Abstractions each 0 failing members.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Networking and Content rethrows carry fixed text with the cause as InnerException; BL-2595 KnownHits rows removed
