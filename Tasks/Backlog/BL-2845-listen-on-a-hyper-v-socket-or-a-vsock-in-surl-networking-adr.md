---
id: BL-2845
title: Listen on a Hyper-V socket or a vsock in Surl.Networking (ADR-0218)
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary/VmSocketEndPoint.cs, Foundation/Surl.Networking.UnitLibrary/VmSocketBindRules.cs, Foundation/Surl.Networking.UnitLibrary/VmSocketConnectionListener.cs, Foundation/Surl.Networking.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2845 — Listen on a Hyper-V socket or a vsock in Surl.Networking (ADR-0218)

## Goal

VmSocketEndPoint (exact sockaddr_vm and SOCKADDR_HV bytes), VmSocketBindRules (takes isWindows and isLinux) and VmSocketConnectionListener serve one listen URL on a Hyper-V socket or a vsock (ADR-0218 decisions 3 to 6, 8).

## Context

Decided by ADR-0218 (Documentation/Planning/Decisions/ADR-0218-surl-listens-on-a-hyper-v-socket-or-a-vsock.md); source: Surly bug report item 9. Model: BL-2836 to BL-2841 (ADR-0217) and the --unix-socket code (ADR-0094).

## Acceptance criteria

- [ ] Serialize and Create are proven as exact bytes on every platform (vsock 16 bytes, Hyper-V 36 bytes, round trip, family number passed as a value); off the right platform the bind fails BindFailed (45) with the decision 3 text (fast tests); a specific VM id peer mismatch is closed; only Surl.Networking constructs the raw-family sockets; the numeric AF_VSOCK 40, AF_HYPERV 34 and HV_PROTOCOL_RAW 1 are named constants with their source; coverage and complexity gates hold.

## Notes

## Log

- 2026-12-11: Created.
