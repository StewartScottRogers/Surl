---
id: BL-2848
title: Integration tests for the VM socket listener: Linux vsock loopback, Windows Hyper-V loopback, real VM by hand (ADR-0218)
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2847, BL-2891]
touches: [Foundation/Surl.Networking.UnitTests, Application/Surl.Api.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2848 — Integration tests for the VM socket listener: Linux vsock loopback, Windows Hyper-V loopback, real VM by hand (ADR-0218)

## Goal

The real transports are proven: Linux vsock:local over HTTP including 20 instances on *, Windows hyperv:loopback with a registered service, and a hand-run real VM checklist (ADR-0218 decision 10).

## Context

Decided by ADR-0218 (Documentation/Planning/Decisions/ADR-0218-surl-listens-on-a-hyper-v-socket-or-a-vsock.md); source: Surly bug report item 9. Model: BL-2836 to BL-2841 (ADR-0217) and the --unix-socket code (ADR-0094).

## Acceptance criteria

- [x] Tests are in the Integration category with [OSCondition] and Assert.Inconclusive naming the missing module or registry key; the first run records whether the BCL Socket accepts the raw families on Linux and Windows and the numeric constants hold (any correction amends ADR-0218); the real VM steps are written in the task Notes.

## Notes

CI run 48984420619 (commit 4b359b7de, job vm-socket-integration, BL-2891): vsock_loopback loaded on ubuntu-latest. Passed: Surl.Api.UnitTests StartAsync_VsockLocalOnAnyPortOnLinux_AnswersAnHttpExchangeOverCidOne and StartAsync_TwentyVsockInstancesOnAnyPort_EachHasItsOwnPortAndAnswersItsOwnExchange; Surl.Networking.UnitTests StartAsync_VsockLocalOnAnyPort_BindsAndReportsThePortTheKernelChose and AcceptAsync_VsockLocalClient_ExchangesBytesBothWays. The first run, 48982779961, failed on MSB1008 in the job's build command; the coordinator's fix in 4b359b7de builds one project per command.

Tests: `Application/Surl.Api.UnitTests/SurlServerTests.VmSocketIntegration.cs` (Integration; Inconclusive when the family, module or registration is missing; none touches the registry) and, from BL-2867, the two Linux vsock tests in `Surl.Networking.UnitTests/VmSocketConnectionListenerTests.cs`.
- Linux: `StartAsync_VsockLocalOnAnyPortOnLinux_AnswersAnHttpExchangeOverCidOne` and `StartAsync_TwentyVsockInstancesOnAnyPort_EachHasItsOwnPortAndAnswersItsOwnExchange`. Need `sudo modprobe vsock_loopback` (kernel 5.6 or later).
- Windows: `StartAsync_HyperVLoopbackWithARegisteredService_AnswersAnHttpExchange` serves `hyperv:loopback:<guid>`; the GUID is the template GUID of port 2761 unless `SURL_TEST_HYPERV_SERVICE` names another (it must be registered by the owner).

Real VM, by hand (never in CI; ADR-0218 decision 10). The owner registers the service; Surl never does:
1. On the Windows host, elevated: choose `$g = '00000ac9-facb-11e6-bd58-64006a7986d3'` (the port 2761 template), `New-Item "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Virtualization\GuestCommunicationServices\$g"`, then `New-ItemProperty` on it `-Name ElementName -Value 'Surl test'`.
2. Guest connects to host (Hyper-V, Linux guest with `CONFIG_HYPERV_VSOCKETS`): on the host run `surl --vm-socket hyperv:children:2761 http://localhost/`. In the guest run `socat - VSOCK-CONNECT:2:2761`, type `GET / HTTP/1.1`, `Host: x`, `Connection: close` and a blank line; expect `HTTP/1.1 200`. The exchange's client is a `hyperv:<vm id>:<service>` peer.
3. Host reaches guest: in the Linux guest run `surl --vm-socket vsock:any:5000 http://localhost/` (warns that every partition is accepted); from the host connect an `AF_HYPERV` socket to the guest's VM id with service `00001388-facb-11e6-bd58-64006a7986d3` (port 5000), send the same request, expect `HTTP/1.1 200` and a `vsock:2:<port>` client. With `vsock:<cid>:5000` and a connection from another CID, the refusal is a PeerRefusedEvent.
4. KVM or VMware guest: as 3 with `vsock:host:5000` in the guest and a host-side `AF_VSOCK` client connecting to the guest's CID.
Record date, host and guest operating systems and the result in this task's Log.

First run, recorded (Windows 2026-12-12 here; Linux in CI run 48984420619, 2026-12-12):
- Linux: the BCL Socket accepted AF_VSOCK (40) through the libc socket() plus SafeSocketHandle path (ADR-0218 Amendment 2); bind, accept and an HTTP exchange over CID 1 worked, with 20 instances side by side on *, so the numeric constants (AF_VSOCK 40, the 16-byte sockaddr_vm) hold.
- Windows 11: AF_HYPERV (34) was accepted and hyperv:loopback:<guid> bound through Surl.Api, but the loopback client connect failed with InvalidArgument for both services registered on this machine, so the Hyper-V client side and loopback stay unproven until the by-hand real-VM run above. HV_PROTOCOL_RAW (1) was used on the client and server sockets.
- ADR-0218: nothing here contradicts it (it already lists these numbers as unverified and Amendment 2 covers Linux); no amendment was needed.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Tests and by-hand procedure written; Windows run Inconclusive (loopback connect InvalidArgument), Linux run pending CI. Criterion left unticked.
- 2026-12-12: Doing -> Blocked. Waiting for BL-2891: CI never runs Integration tests, so the Linux vsock tests need a job of their own; Hyper-V loopback was Inconclusive here (connect InvalidArgument)
- 2026-12-12: Blocked -> Doing. Linux results recorded from CI run 48984420619
- 2026-12-12: Doing -> Done. Tests written; Linux vsock tests passed in CI run 48984420619, Windows Hyper-V loopback Inconclusive (connect InvalidArgument), real-VM steps in Notes, first-run results recorded
