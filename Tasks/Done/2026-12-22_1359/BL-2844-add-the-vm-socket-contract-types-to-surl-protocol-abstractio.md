---
id: BL-2844
title: Add the VM socket contract types to Surl.Protocol.Abstractions (ADR-0218)
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/VmSocketAddress.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/VmSocketPeer.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/ListenUrl.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/ListenerBindFailure.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2844 — Add the VM socket contract types to Surl.Protocol.Abstractions (ADR-0218)

## Goal

VmSocketAddress (parsed, validated hyperv: and vsock: endpoints, template-GUID arithmetic), ListenUrl.VmSocket, VmSocketPeer and the ListenerBindFailure members VmSocketUnsupported, VmSocketFamilyUnavailable, VmSocketServiceNotRegistered and VmSocketEndpointInvalid exist (ADR-0218 decisions 1, 8, 11).

## Context

Decided by ADR-0218 (Documentation/Planning/Decisions/ADR-0218-surl-listens-on-a-hyper-v-socket-or-a-vsock.md); source: Surly bug report item 9. Model: BL-2836 to BL-2841 (ADR-0217) and the --unix-socket code (ADR-0094).

## Acceptance criteria

- [x] Every grammar form and every refusal of ADR-0218 decision 1 is a fast test passing on all platforms; VmSocketPeer.ToString() is vsock:<cid>:<port> or hyperv:<vm id>:<service id>; coverage and complexity gates hold.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. VM socket contract types added; Abstractions 100% line and branch, CRAP 9; ADR-0218 constants verified
