---
id: BL-2698
title: Listen on a Hyper-V socket in Surl.Networking
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2697]
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2698 — Listen on a Hyper-V socket in Surl.Networking

## Goal

`Surl.Networking` has a `HyperVSocketEndPoint` (`AF_HYPERV` = 34, `SOCKADDR_HV`: family, reserved, VM id GUID, service id GUID) and a listener that binds it on Windows and hands each accepted connection to the protocol server as an `IConnection`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 9. ADR-0218 (BL-2697) is the design.

The models are `UnixSocketFileEndPoint` (a custom `EndPoint`) and `UnixSocketConnectionListener`. Use the protocol type ADR-0218 records (`HV_PROTOCOL_RAW` = 1).

Oracle: specification (ADR-0210, ADR-0218): Microsoft's Hyper-V socket documentation for `SOCKADDR_HV`'s layout and the well-known VM ids (`HV_GUID_WILDCARD`, `HV_GUID_LOOPBACK`, `HV_GUID_PARENT`).

## Acceptance criteria

- [ ] The endpoint serializes to the `SOCKADDR_HV` bytes the documentation gives, with GUIDs in the documented byte order, and reads them back (a platform-neutral test on the bytes).
- [ ] A test marked `[OSCondition(OperatingSystems.Windows)]` binds the wildcard or loopback VM id with a test service GUID where the host allows it. Where it does not, because the service is not registered or Hyper-V is absent, the test asserts the bind fails with the `ListenerBindFailure` ADR-0218 names and is marked Inconclusive, never failed.
- [ ] The listener hands connections over and honours the connection limits (a test over an injected socket factory, so no VM is needed).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass on every platform, and `Surl.Networking.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
