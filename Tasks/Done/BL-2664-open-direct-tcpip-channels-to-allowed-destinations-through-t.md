---
id: BL-2664
title: Open direct-tcpip channels to allowed destinations through the origin connector (RFC 4254 section 7.2)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2663]
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2664 — Open direct-tcpip channels to allowed destinations through the origin connector (RFC 4254 section 7.2)

## Goal

Given allowed destinations and an `IOriginConnector`, the SSH server confirms a `direct-tcpip` channel to an allowed host and port, and relays bytes both ways with window flow control. Every other `direct-tcpip` request is refused with the reason code the ADR-0051 amendment names.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 1. In the repro, the jump host refuses `127.0.0.1:8080` with reason 1, and the Curl port's client exits 7. BL-2663's ADR-0051 amendment is the design.

Where to start:
- `SshConnectionProtocol.cs`, which refuses `direct-tcpip` today.
- `SshChannelOpenFailureReason.cs`.
- `IOriginConnector` and `InMemoryOriginConnector` (`Surl.Protocol.Abstractions`), which the HTTP proxy uses.

Do not wire the option here; BL-2665 does.

Oracle: specification (ADR-0210). Test bytes are written from:
- RFC 4254 sections 5.1 to 5.3 and 7.2 (`SSH_MSG_CHANNEL_OPEN` for `direct-tcpip` with host, port, originator address and port);
- `CHANNEL_OPEN_CONFIRMATION` and `CHANNEL_OPEN_FAILURE`;
- `CHANNEL_DATA`, `WINDOW_ADJUST`, `EOF` and `CLOSE`.

## Acceptance criteria

- [x] With no allowed destination, `direct-tcpip` is refused with reason 1 exactly as today (a test).
- [x] An allowed destination is confirmed, bytes written on the channel reach the in-memory origin, and the origin's reply comes back as `CHANNEL_DATA` within the window (tests).
- [x] A destination not allowed gets reason 1 (Administratively prohibited), an origin connect that fails gets reason 2 (Connect failed), and a ninth-plus-one channel gets reason 4, never exception text (NFR-019) (tests). A malformed direct-tcpip open is DISCONNECT 2.
- [x] The origin closing sends `EOF` and `CLOSE`, and the client's `CLOSE` closes the origin (tests).
- [x] A `drop` fault scoped to `command=direct-tcpip` cuts the session, a `delay` holds the open, an `error` answers reason 2, all after the allow check and before the connect (tests).
- [x] One exchange per forwarded channel (and per refusal) is published on the event stream with scheme `ssh`, command `direct-tcpip`, target `<host>:<port>` and the bytes each way (tests).
- [x] `SshForwardingRule` parses and applies the ADR-0051 Amendment 3 destination grammar (loopback when bare, `*`, names, ranges, port ranges) (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Ssh.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0051 Amendment 3 decided: SshForwardingRule, reasons 1/2/4, events, delay/drop/error faults; criteria adjusted.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. The SSH server opens direct-tcpip channels to allowed destinations through the origin connector, with reasons 1/2/4, faults, events and SshForwardingRule
