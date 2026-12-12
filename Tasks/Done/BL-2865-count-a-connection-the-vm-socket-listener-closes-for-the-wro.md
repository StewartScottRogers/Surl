---
id: BL-2865
title: Count a connection the VM socket listener closes for the wrong VM id as a refused connection in the event stream (ADR-0218 decision 6)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary/VmSocketConnectionListener.cs, Foundation/Surl.Networking.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Core.UnitLibrary, Application/Surl.Api, Application/Surl.Control.UnitLibrary, Application/Surl.Mcp.UnitLibrary]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2865 — Count a connection the VM socket listener closes for the wrong VM id as a refused connection in the event stream (ADR-0218 decision 6)

## Goal

When a VM socket listen URL names one VM id and a peer from another VM connects, the instance's event stream shows the connection refused, as ADR-0218 decision 6 says, instead of the connection vanishing silently.

## Context

Found by BL-2698 (2026-12-11, d419cc030), which built `VmSocketConnectionListener` in `Surl.Networking`. It closes a wrong-VM peer (or one whose peer cannot be read) unanswered, but has no hook to publish anything: ADR-0218 line 103 says the peer is "counted as a refused connection in the event stream".

No refused-connection event type exists in `Surl.Protocol.Abstractions` today (searched 2026-12-11). Start by finding how the serving engine already reports connections it refuses (the connection limit, `--max-connections`, and the Unix socket and named-pipe listeners) and reuse that path; only if none exists, decide in an ADR-0218 amendment which event carries it and widen `touches` to the files that need it (Abstractions event, the listener seam, and the hosts' event mappings in `Surl.Api`, `Surl.Mcp` and `Surl.Control` if a new event kind appears). Observable: one event stream; recording, assertions and `Surl.Mcp` subscribe to it.

## Acceptance criteria

- [x] A fast test on every OS drives `VmSocketConnectionListener` through its injected socket seam with a peer whose VM id differs from the listen URL's, and asserts one refused-connection event naming the peer (`VmSocketPeer`) and the reason, and that the connection was closed unanswered.
- [x] A peer whose address cannot be read is refused the same way, with its own reason.
- [x] A listen URL that accepts every partition publishes no refusal for any VM id.
- [x] `Surl.Networking.UnitLibrary` (and any library the change touches) measures 100% line and branch with `Measure-CodeQuality.ps1`, CA1502 at most 10.
- [x] ADR-0218 and `Surl.Networking`'s `CLAUDE.md` name the event that carries the refusal.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. PeerRefusedEvent published through IConnectionListener.ReportRefusedPeersTo; ADR-0218 amendment 1; coverage 100/100
