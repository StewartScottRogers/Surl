---
id: BL-2663
title: Decide in an ADR-0051 amendment how the SSH server opens direct-tcpip channels when allowed
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0051-the-ssh-transport-host-keys-and-user-authentication.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2663 — Decide in an ADR-0051 amendment how the SSH server opens direct-tcpip channels when allowed

## Goal

An amendment to ADR-0051 decides the opt-in that lets `surl`'s SSH server stand in for a bastion by opening RFC 4254 `direct-tcpip` channels. It covers the option, the allowed destinations, the refusals, and the three hosts' surfaces.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 1. Waiting on it: `ssh-jump-reach-a-server-through-a-jump-host`, with its C# twin (a `Surl.Api` bastion) and its agent twin (a `start_server` bastion through `arguments`).

Today `SshConnectionProtocol` refuses every `direct-tcpip` with reason 1, administratively prohibited. ADR-0051 calls that a sound default.

Oracle: specification (ADR-0210), RFC 4254 section 7.2, with the reason codes of section 5.1. Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has no `--ssh-jump`, and libssh2 in curl opens no `direct-tcpip` channel, so upstream curl cannot drive it. `sftp` and `scp` are original schemes, so the Curl port is never their test client either: the unit tests replay RFC 4254 bytes.

The report asks that destinations be limited to loopback or a list, "as `--proxy-allow-origin` does for the proxy".

## Acceptance criteria

- [x] ADR-0051 gains a dated amendment, "Decided by Claude under Stewart's delegation", that decides:
  - the option (planning name `--allow-tcp-forwarding`) and its grammar for allowed destinations (host or prefix, and port), with loopback only when given bare;
  - that it is a loosening that warns at start.
- [x] The amendment decides how the channel reaches the destination: through `IOriginConnector`, so the protocol server constructs no socket and tests run in memory. It also decides the reason code for a destination not allowed (1) and for a connect that fails (2, connect failed), and the window and packet sizes.
- [x] The amendment decides what the event stream shows (an exchange per forwarded channel, or the SSH exchange's own events) and which fault rules apply (`drop` and `delay`, scoped by `command=direct-tcpip`).
- [x] The amendment names `SurlServerOptions`' member, `start_server`'s reach through `arguments`, and the `ssh` and `security` `--aihelp` topics.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0051 Amendment 3 decides the SSH direct-tcpip opt-in; BL-2664 to BL-2667 adjusted
