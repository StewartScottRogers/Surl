---
id: BL-3119
title: Decide how listeners read a PROXY protocol header
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0239-how-listeners-read-a-proxy-protocol-header.md, Documentation/Planning/Decisions/README.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3119 — Decide how listeners read a PROXY protocol header

## Goal

ADR-0239 says how a listener reads a PROXY protocol header, so BL-3120 to BL-3122, BL-3098 and BL-3099 can be built without a question.

## Context

Part of BL-3088. `curl --haproxy-protocol` and `--haproxy-clientip` (version 1, TCP) fail against `surl` (HTTP `400`,
HTTPS exit 35, FTP exit 67, SMTP exit 55). Only the upstream test-case server reads the header
(`HttpUpstreamTestCaseProxyHeader.cs`). The header comes before TLS, so `ServingEngine.SecureThenServeAsync`
(`Foundation/Surl.Core.UnitLibrary`) must read it before the handshake without consuming a byte past it. Format:
https://www.haproxy.org/download/3.0/doc/proxy-protocol.txt. Measure curl 8.21.0 with `Record-CurlExchange.ps1`
(ADR-0003); curl sends version 1 only, so version 2 comes from the specification. Already asked for: off by default,
warned, on every listener, versions 1 and 2.

## Acceptance criteria

- [x] The ADR names the option (curl's name where a server-side meaning exists), and whether a connection without a header is served or closed once it is on.
- [x] It says which listen URLs the option covers (TCP, implicit TLS, proxy, Unix socket, pipe, vsock, data connections, datagram and QUIC), and why any is left out.
- [x] It says where the claimed client address is used: exchange log, event stream, `--max-connections-per-address`, fault rules and logins; and what a test sees.
- [x] It says what malformed, over-long, `UNKNOWN` and `LOCAL` headers do, which clock bounds the read, and what the event stream carries.
- [x] It records the bytes measured from curl 8.21.0 for both options, is marked "Decided by Claude under Stewart's delegation", and is listed in the ADR index.
- [x] Anything it decides that BL-3120 to BL-3122, BL-3098 and BL-3099 do not cover is filed as a new task.

## Notes

ADR-0239 written. curl 8.21.0 also sends the header on passive FTP data connections; filed as BL-3191, which BL-3098 now waits for. BL-3121 also touches PeerRefusedEvent.cs for the three refusal reasons.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. ADR-0239 decides how listeners read a PROXY protocol header.
