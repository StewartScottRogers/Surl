---
id: BL-2675
title: Decide the Oblivious HTTP relay and gateway's design (RFC 9458)
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0215-the-oblivious-http-relay-and-gateway.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md, Documentation/Planning/Decisions/ADR-0002-mirror-the-curl-ports-project-map.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2675 — Decide the Oblivious HTTP relay and gateway's design (RFC 9458)

## Goal

ADR-0215 designs an opt-in Oblivious HTTP relay and gateway on `surl`'s HTTP listener, so that an OHTTP client's request reaches a `surl` target with each party seeing only what RFC 9458 lets it see.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 5. Waiting on it: `ohttp-relay-send-a-request-through-oblivious-http`, with its C# twin ("the relay and gateway as Surl.Api listeners in process, in front of the Surl.Api target") and its agent twin (as `surl-mcp` listeners).

Oracle: specification (ADR-0210).
- RFC 9458 (OHTTP: key configuration section 3, encapsulation section 4, the HTTP usage of sections 5 to 6, media types `message/ohttp-req`, `message/ohttp-res` and `application/ohttp-keys`).
- RFC 9292 (Binary HTTP).
- RFC 9180 (HPKE).
- RFC 9540 (gateway key discovery) where used.

Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has no OHTTP option, and upstream curl cannot encapsulate. So the unit tests use RFC 9458 Appendix A's worked example as their vectors.

## Acceptance criteria

- [x] `ADR-0215-the-oblivious-http-relay-and-gateway.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides placement: `Cryptography/Surl.Cryptography.Hpke.UnitLibrary` (HPKE, BCL `AesGcm` and HKDF, X25519 from `Surl.Cryptography.Curve25519`) and `Protocols/Http/Surl.ObliviousHttp.UnitLibrary` (Binary HTTP and OHTTP), each added to ADR-0002 decision 3's table by an amendment.
- [x] The gateway: the option (planning name `--ohttp-gateway <path>`), where the key configuration is served, how its key is chosen (generated from the seedable random source, or a key file), and that an inner request is answered by the same instance's HTTP answerer (the target co-located, as RFC 9458 allows), so routes, files and logins apply to it.
- [x] The relay: the option (planning name `--ohttp-relay <path>=<gateway URL>`), forwarding through `IOriginConnector` with only the fields RFC 9458 section 6 allows, and confined to loopback in `surl-mcp`.
- [x] Stand-in:
  - what the event stream shows, both the outer exchange and the decapsulated inner request;
  - which faults apply at the relay and at the gateway;
  - how a test reads the key configuration back;
  - determinism of the key and of the response nonces under a seed.
- [x] The ADR names the `SurlServerOptions` members, `start_server`'s reach and the `--aihelp` topic, and `Documentation/Product/Requirements.md` gains the row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Decided in ADR-0215; follow-on tasks BL-2676 to BL-2683 amended and BL-2784 and BL-2785 filed.
- 2026-12-11: Doing -> Done. ADR-0215 decides the Oblivious HTTP relay and gateway; BL-2676 to BL-2683 amended, BL-2784 and BL-2785 filed
