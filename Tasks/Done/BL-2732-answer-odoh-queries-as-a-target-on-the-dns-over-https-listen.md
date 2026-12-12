---
id: BL-2732
title: Answer ODoH queries as a target on the DNS-over-HTTPS listener
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2731]
touches: [Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2732 — Answer ODoH queries as a target on the DNS-over-HTTPS listener

## Goal

With ADR-0222's opt-in, the DNS-over-HTTPS handler does two new things:
- serves `GET /.well-known/odohconfigs` as `application/octet-stream` with the configs;
- answers a `POST` of `application/oblivious-dns-message` to the target path by opening the query, answering it from the zones, and sealing the answer.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 15. ADR-0222 (BL-2730) is the design, and BL-2731 built the encodings. `DnsOverHttpsHandler` and `DnsQueryAnswerer` are where this lands. The opt-in arrives as constructor data; BL-2734 adds the option.

Oracle: specification (ADR-0083, ADR-0210): RFC 9230 sections 4.2 (target paths and media type), 6 and 7 (errors: `400` for a malformed message, `401` for a key ID it does not hold).

## Acceptance criteria

- [x] `GET /.well-known/odohconfigs` answers the configs when opted in, and `404` as before when not (tests).
- [x] A sealed query for a name in the zone gets `200` with `application/oblivious-dns-message`, and the test client opens it to the zone's answer (a test over HTTP/1.1 and one over HTTP/2).
- [x] A malformed message, wrong message type, bad padding or failed decryption is `400`, an unknown key ID `401` (checked before decryption), a body over 65,535 plus header `413` (tests), and the configs path answers `405` with `Allow: GET, HEAD` to other methods and answers `HEAD` without a body.
- [x] `ObliviousDnsEvent` (record, role `target`: name, type, response code, status) is added to `Surl.Protocol.Abstractions` and reaches the hosts as ADR-0171 says; a test sees it.
- [x] The event stream shows the name asked and the answer, as ADR-0222 names them (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

- Handler: `DnsOverHttpsHandler` is now partial; the ODoH target code is in `DnsOverHttpsHandler.Oblivious.cs`, an optional `obliviousTarget` constructor argument (BL-2734 adds the option and composes it). The body limit is `MaxObliviousMessageLength` (1+2+32+2+65535); the answer DNS message is cut to 65048 bytes so it still seals into one 65535-byte field.
- `ObliviousDnsEvent` reaches Surl.Api (`SurlEventKind.ObliviousDns`), Surl.Mcp (`oblivious_dns`, `role`) and the control endpoint (`role`, `record_type`, `response_code`, `target_host`, `target_path`, `status`).
- Unverified: the BL-2731 caution (key_id input, response-salt length prefix, Q_plain padding) was not re-checked against the verbatim RFC 9230; no BL-2731 code changed here.
- Measured with Measure-CodeQuality.ps1: DnsQuery, Protocol.Abstractions, Control and Mcp UnitLibrary and Surl.Api all 100% line and 100% branch, no failing member.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0222 decided: the target is on the DoH listener (dns:// with --dns-transport https), POST /dns-query of the oblivious media type; statuses and ObliviousDnsEvent as ADR-0222 decisions 3 and 5. Criteria adjusted. Context: the listener is TLS-only, so tests use the fake listener.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. A DoH listener opted in with an ObliviousDohTarget serves the ODoH configs and answers sealed queries (RFC 9230 statuses), publishing ObliviousDnsEvent to the three hosts
