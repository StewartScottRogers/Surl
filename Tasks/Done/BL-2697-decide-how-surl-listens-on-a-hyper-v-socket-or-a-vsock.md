---
id: BL-2697
title: Decide how surl listens on a Hyper-V socket or a vsock
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0218-surl-listens-on-a-hyper-v-socket-or-a-vsock.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2697 — Decide how surl listens on a Hyper-V socket or a vsock

## Goal

ADR-0218 decides the option that serves a stream protocol on a virtual machine socket: a Hyper-V socket (`AF_HYPERV`, service GUID) on Windows, or a vsock (`AF_VSOCK`, CID and port) on Linux.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 9. Waiting on it: `vm-socket-fetch-between-a-virtual-machine-and-its-host`, with its C# twin (an in-process server on a Hyper-V socket) and its agent twin (a `start_server` server behind a Hyper-V relay).

Oracle: specification (ADR-0210). Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has no vsock or Hyper-V option. The transport is judged by:
- Microsoft's "Make your own integration services" (Hyper-V sockets: `SOCKADDR_HV`, `HV_GUID_*`, service GUID registration);
- Linux `vsock(7)` (`sockaddr_vm`, `VMADDR_CID_ANY`).

.NET `Socket` takes these through a custom `EndPoint` whose `Serialize` writes the socket address. That is BCL, with no package.

## Acceptance criteria

- [x] `ADR-0218-surl-listens-on-a-hyper-v-socket-or-a-vsock.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides:
  - the option's name and grammar for both families (planning name `--vm-socket`, for example `hyperv:<vm id>:<service GUID>` and `vsock:<cid>:<port>`);
  - its pairing with listen URLs;
  - the refusals on a platform without the family, with exit codes;
  - whether the Hyper-V service GUID must be registered in the registry first, and that `surl` never writes the registry.
- [x] The ADR states who may connect (the host only, a VM only, or any partition) by default, as secure by default requires, and which addresses count as local for `StartServerSafetyCheck`.
- [x] The ADR states how tests prove the endpoint's socket address bytes without a VM (a serialization test), and which tests need a real VM and so are `Integration`.
- [x] The ADR names the `SurlServerOptions` member, `start_server`'s reach and the `listen-urls` `--aihelp` topic. `Documentation/Product/Requirements.md` gains the row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0210 decision 3: Hyper-V socket and vsock are Surl.Networking transport options, not extended servers; SURL_EXTENSIONS does not affect them and the Curl port is never their client.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0218 decided (--vm-socket hyperv: and vsock:), README row and FR-099 added, BL-2844 to BL-2848 filed
