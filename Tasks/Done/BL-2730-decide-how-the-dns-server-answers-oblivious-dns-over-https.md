---
id: BL-2730
title: Decide how the DNS server answers Oblivious DNS over HTTPS
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622, BL-2675]
touches: [Documentation/Planning/Decisions/ADR-0222-the-dns-server-answers-oblivious-dns-over-https.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md, Documentation/Planning/Decisions/ADR-0002-mirror-the-curl-ports-project-map.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2730 — Decide how the DNS server answers Oblivious DNS over HTTPS

## Goal

ADR-0222 decides the shape of an ODoH target and proxy (RFC 9230):
- **Target.** One `ObliviousDoHConfig` at `/.well-known/odohconfigs`, plus `POST`s of `application/oblivious-dns-message` that are opened and answered from the zones `surl` serves.
- **Proxy.** It takes `POST`s with `targethost` and `targetpath` and passes them to the target without the client's headers.
- **Placement.** Both live beside the DNS-over-HTTPS handler in `Surl.Extended.Protocol.DnsQuery`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 15. Waiting on it: `oblivious-doh-hide-lookups-from-the-resolver` and its C# and agent twins. In the repro, no `/.well-known/odohconfigs` is served, so the Curl port's client exits 6.

What exists:
- `DnsOverHttpsHandler` (path `/dns-query`) in `Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary`;
- `DnsConnectionRoutingProtocolServer` in `Surl.Composition`, which routes HTTP requests to it.

HPKE comes from `Cryptography/Surl.Cryptography.Hpke` (BL-2676, decided in ADR-0215, BL-2675). DnsQuery referencing it is an ADR-0002 table row this ADR adds.

Oracle: specification (ADR-0083, ADR-0210):
- RFC 9230 sections 4 to 7 (`ObliviousDoHConfigs` encoding, message format, key derivation from HPKE `Export`, padding, proxy and target behaviour, error status codes);
- RFC 9180 for HPKE.

DnsQuery is an extended server, so its unit tests replay bytes written from the RFC, and the Curl port's client may connect only in `Integration` tests (BL-2737). Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has no `--odoh-*`. The report's "as Curl ADR-1127 expects them" is context, never an expected value.

## Acceptance criteria

- [x] `ADR-0222-the-dns-server-answers-oblivious-dns-over-https.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides:
  - the HPKE suite (DHKEM(X25519, HKDF-SHA256), HKDF-SHA256, AES-128-GCM, as RFC 9230 section 6 requires at least);
  - the key's source (generated from the seedable random source, or a file);
  - the opt-in for target and proxy;
  - their paths;
  - the DnsQuery ADR-0002 table row.
- [x] The ADR decides the proxy's limits: which targets it may reach (none but the instance's own unless a test widens it, as secure by default requires), the outbound seam it uses (`IOriginConnector`), and its error answers (RFC 9230 section 4.3's).
- [x] Stand-in: what the event stream shows (the query opened, the name asked, the answer sealed), the faults that apply, determinism of the key and the responses, and that the zones are the DNS store's.
- [x] The ADR names the `SurlServerOptions` reach, `start_server`'s reach and the `dns` `--aihelp` topic. `Documentation/Product/Requirements.md` gains the row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0222 decides ODoH target and proxy on the DoH listener; BL-2805 and BL-2806 filed, BL-2731 to BL-2737 and BL-2785 adjusted
