---
id: BL-2699
title: Listen on a vsock in Surl.Networking
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2698]
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2699 — Listen on a vsock in Surl.Networking

## Goal

`Surl.Networking` has a `VsockEndPoint` (`AF_VSOCK` = 40, `sockaddr_vm`: family, reserved, port, CID) and binds it on Linux with the listener BL-2698 built.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 9. ADR-0218 (BL-2697) is the design. BL-2698 built the Hyper-V endpoint and listener; reuse the listener.

Oracle: specification (ADR-0210, ADR-0218): `vsock(7)` for `sockaddr_vm`'s layout and `VMADDR_CID_ANY`, `VMADDR_CID_LOCAL` and `VMADDR_CID_HOST`.

## Acceptance criteria

- [ ] The endpoint serializes to `sockaddr_vm`'s bytes and reads them back (a platform-neutral test on the bytes).
- [ ] A test marked `[OSCondition(OperatingSystems.Linux)]` binds `VMADDR_CID_LOCAL` (loopback vsock) where the kernel has `vsock_loopback`, connects, and exchanges bytes. Where the kernel lacks it, the test asserts the bind failure and is marked Inconclusive, never failed.
- [ ] On Windows and macOS, the option's refusal is the one ADR-0218 names (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass on every platform, and `Surl.Networking.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
