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
completed: 2026-12-12
---
# BL-2845 — Listen on a Hyper-V socket or a vsock in Surl.Networking (ADR-0218)

## Goal

VmSocketEndPoint (exact sockaddr_vm and SOCKADDR_HV bytes), VmSocketBindRules (takes isWindows and isLinux) and VmSocketConnectionListener serve one listen URL on a Hyper-V socket or a vsock (ADR-0218 decisions 3 to 6, 8).

## Context

Decided by ADR-0218 (Documentation/Planning/Decisions/ADR-0218-surl-listens-on-a-hyper-v-socket-or-a-vsock.md); source: Surly bug report item 9. Model: BL-2836 to BL-2841 (ADR-0217) and the --unix-socket code (ADR-0094).

## Acceptance criteria

- [x] Serialize and Create are proven as exact bytes on every platform (vsock 16 bytes, Hyper-V 36 bytes, round trip, family number passed as a value): VmSocketEndPointTests Serialize_HyperV_IsSockaddrHvWithWindowsGuidByteOrder, Serialize_VsockLocalPort5000_IsSockaddrVm, Serialize_VsockAnyAny_IsAllOnesPortAndCid, Create_HyperVBytes_ReadsBackTheSameAddress, Create_VsockBytes_ReadsBackTheSameAddress.
- [x] Off the right platform the bind fails in Surl.Networking with ListenerBindFailure.VmSocketUnsupported and makes no socket: VmSocketConnectionListenerTests StartAsync_FamilyMissingOnThePlatform_IsVmSocketUnsupportedAndMakesNoSocket, StartAsync_HyperVOffWindows_IsVmSocketUnsupported, StartConnectionListenerAsync_VsockListenUrlOffLinux_IsVmSocketUnsupported; VmSocketBindRulesTests FindRefusalBeforeBinding_IsUnsupportedWhereTheFamilyDoesNotExist.
- [x] That failure reaches the user as BindFailed (45) with the decision 3 text: done by BL-2872 (ddb9aa013), `FormatBindFailure` words `VmSocketUnsupported` as `(45) Hyper-V sockets exist only on Windows` or `(45) vsock sockets exist only on Linux`, pinned by `VmSocketBindFailureTests`.
- [x] A specific VM id peer mismatch is closed: VmSocketConnectionListenerTests AcceptAsync_EndpointNamesOneVmAndThePeerIsNotThatVm_ClosesItUnansweredAndKeepsWaiting; VmSocketBindRulesTests AdmitsPeer_SpecificVm_AdmitsOnlyThatVm.
- [x] Only Surl.Networking constructs the raw-family sockets (searched the tree: no other `(AddressFamily)34/40` or `(ProtocolType)1`).
- [x] AF_VSOCK 40, AF_HYPERV 34 and HV_PROTOCOL_RAW 1 are named constants with their source: VmSocketBindRules.VsockAddressFamily (linux/socket.h), HyperVAddressFamily (ws2def.h), HyperVRawProtocol (hvsocket.h); pinned by VmSocketBindRulesTests.Constants_AreTheDocumentedNumbers.
- [x] Coverage and complexity gates hold: Measure-CodeQuality.ps1 -Library Surl.Networking.UnitLibrary measured 100% line, 100% branch, max CA1502 complexity 7.

## Notes

- 2026-12-11 (coordinator): BL-2698 (d419cc030) built all three files this task names, for Hyper-V and vsock together. What is left is to check each criterion above against that code and close the gaps, not to build it again. Known from BL-2698's report: the refusal is `ListenerBindFailure.VmSocketUnsupported`, so check that the command line turns it into exit 45 with decision 3's text; AF_VSOCK 40 is still unverified (no Linux here) and AF_HYPERV 34 / HV_PROTOCOL_RAW 1 are confirmed only by Windows accepting them and third-party header copies, so check the constants name their source. The event for a refused wrong-VM peer is BL-2865, not this task. If every criterion already holds, tick them with the evidence and move this task to Done.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Blocked. Waiting on BL-2872: the (45) wording for VmSocketUnsupported lives in Surl.Composition, outside this task's touches. All other criteria ticked.
- 2026-12-12: Blocked -> Doing.
- 2026-12-12: Doing -> Done. every criterion met: BL-2698/BL-2699 code, BL-2872 wording
