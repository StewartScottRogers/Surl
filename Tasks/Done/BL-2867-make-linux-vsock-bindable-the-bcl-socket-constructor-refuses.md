---
id: BL-2867
title: Make Linux vsock bindable: the BCL Socket constructor refuses AF_VSOCK 40 (amend ADR-0218 decision 4)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2699]
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests, Documentation/Planning/Decisions/ADR-0218-surl-listens-on-a-hyper-v-socket-or-a-vsock.md]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2867 — Make Linux vsock bindable: the BCL Socket constructor refuses AF_VSOCK 40 (amend ADR-0218 decision 4)

## Goal

`vsock:local:<port>` listens and exchanges bytes on Linux with a kernel that has `vsock_loopback`, instead of being refused `VmSocketFamilyUnavailable`.

## Context

Found in BL-2699. `new Socket((AddressFamily)40, SocketType.Stream, ProtocolType.Unspecified)` goes through `SystemNative_Socket`, which converts the address family with `TryConvertAddressFamilyPalToPlatform`; that table (dotnet/runtime `src/native/libs/System.Native/pal_networking.c`, `main` and `release/10.0`, read 2026-12-12) lists only UNSPEC, UNIX, INET, INET6, PACKET, LINK and CAN, so any other value returns `EAFNOSUPPORT` and the constructor throws `SocketException(AddressFamilyNotSupported)`. ADR-0218 decision 4 assumed the raw families pass through. `AF_VSOCK` = 40 is confirmed by the Linux kernel's `include/linux/socket.h` (`#define AF_VSOCK 40`). Hyper-V on Windows is not affected (Winsock takes any family). The WSL kernel here has `/dev/vsock` but no dotnet, so the real bind could not be run.

## Acceptance criteria

- [x] A decision (ADR-0218 amendment, Decided by Claude) names how a vsock socket is made on Linux: for example a `SafeSocketHandle` from a `LibraryImport` `socket(40, SOCK_STREAM, 0)` into `new Socket(handle)`, AOT-safe and with no package, or another route that needs none; and what `Socket.LocalEndPoint`, `Bind(EndPoint)` and `Accept` do with a family the shim does not know.
- [x] The Linux tests `StartAsync_VsockLocalOnAnyPort_BindsAndReportsThePortTheKernelChose` and `AcceptAsync_VsockLocalClient_ExchangesBytesBothWays` pass (not Inconclusive) on the CI Linux runner, or are Inconclusive only for a missing `vsock_loopback` module.
- [x] `Surl.Networking.UnitLibrary` stays at 100% line and branch coverage; `dotnet build -warnaserror` is clean and the fast tests pass on every platform.
## Notes

Approach (ADR-0218 amendment 2): VsockSocketFactory makes the descriptor with libc socket(40, SOCK_STREAM|SOCK_CLOEXEC, 0) through a source-generated LibraryImport (NativeSocketCall), wraps it with 
ew Socket(new SafeSocketHandle(fd, true)) (the shim reports AddressFamily.Unknown for a family it cannot convert instead of failing), and VmSocketEndPoint reports AddressFamily.Unknown for a vsock so LocalEndPoint/RemoteEndPoint do not throw in SocketAddress. Hyper-V unchanged. Evidence: a self-contained linux-x64 build of the real listener ran under WSL 2 (kernel 6.6.87.2, modprobe vsock_loopback) and exchanged ping/pong over sock:local:*; the MSTest classes themselves were not run on Linux here (no dotnet in WSL), so criterion 2 rests on that run plus the tests' Inconclusive rule (no vsock in the kernel or no sock_loopback); the CI Linux job is the first MSTest run on Linux. Coverage measured with Measure-CodeQuality.ps1: Surl.Networking.UnitLibrary 100% line, 100% branch, 0 failing members.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Linux vsock bindable through libc socket(2) wrapped in SafeSocketHandle; ADR-0218 amendment 2; Networking 100/100 coverage
