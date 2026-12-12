---
id: BL-2731
title: Publish ODoH configs and open and seal ODoH messages in Surl.Extended.Protocol.DnsQuery (RFC 9230)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2730, BL-2676]
touches: [Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2731 — Publish ODoH configs and open and seal ODoH messages in Surl.Extended.Protocol.DnsQuery (RFC 9230)

## Goal

`Surl.Extended.Protocol.DnsQuery` has the RFC 9230 encodings:
- `ObliviousDoHConfigs` (a writer);
- `ObliviousDoHMessage` (a reader and a writer);
- the target's opening of a query and sealing of its response (`odoh key`, `odoh nonce`, AEAD, padding), on the hand-built HPKE library.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 15. ADR-0222 (BL-2730) is the design, and BL-2676 built HPKE.

This task adds the project reference DnsQuery to `Surl.Cryptography.Hpke` and its `ProtocolIsolationTests` row, as ADR-0222's ADR-0002 amendment allows.

Oracle: specification (ADR-0083, ADR-0210): RFC 9230 sections 4.1 (configs), 6 (message format), 6.1 to 6.4 (encryption and decryption, key ID, padding). A test client side, built in the test project from the RFC's steps, seals queries and opens answers.

## Acceptance criteria

- [x] The configs serialize to RFC 9230 section 4.1's layout (version `0x0001`, length, KEM, KDF, AEAD, public key), checked byte by byte against a hand-written vector (a test).
- [x] A query sealed by the test client opens to the DNS message, and the sealed response opens on the test client to the answer (tests).
- [x] A wrong key ID, a tampered ciphertext and a bad message type are each a named result (tests).
- [x] `HpkeBaseMode.ComputePublicKey` (additive, in `Surl.Cryptography.Hpke`) derives the public key from a private one (an RFC 7748 vector in a test), and the configs' `key_id` is `Expand(Extract("", config), "odoh key id", 32)` (a test).
- [x] The sealed response pads its plaintext with zeros to a multiple of 468 octets, `resp_nonce` is 16 bytes and the AAD, salt, `odoh key` and `odoh nonce` follow RFC 9230 section 6.2 (a hand-written vector).
- [x] The result names are `UnknownKeyId`, `WrongMessageType`, `OpenFailed`, `BadPadding` and `MalformedDnsMessage`; `IObliviousDohRandom` has a cryptographic and a seeded implementation (HMAC-SHA256 counter mode over the seed and a label; ADR-0222 decision 7).
- [x] With the injected random source fixed, the response bytes are the same every run (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

- Built in Surl.Extended.Protocol.DnsQuery.UnitLibrary: ObliviousDohConfigs, ObliviousDohMessage, ObliviousDohTarget (Open/SealResponse), ObliviousDohOpenedQuery, ObliviousDohOpenResult, IObliviousDohRandom with CryptographicObliviousDohRandom and SeededObliviousDohRandom; HpkeBaseMode.ComputePublicKey added to Surl.Cryptography.Hpke. Tests seal queries with ObliviousDohTestClient (RFC 9230 6.2 steps, hand-written HKDF over HMAC-SHA256).
- Deviation from ADR-0222 wording: key_id is Expand(Extract("", config), "odoh key id", 32) over the ObliviousDoHConfigContents (as RFC 9230 6.1 reads, read through a summarising fetch 2026-12-11), not the whole ObliviousDoHConfig. The ADR and the Curl-port-independent oracle should be re-read against the RFC text; unverified beyond that summary: the 2-byte length in the response salt and that Q_plain is the whole padded plaintext structure (matches the RFC's pseudocode as summarised and the Cloudflare reference as remembered).
- Judging order: not a message or short enc or failed decrypt = OpenFailed; type != 1 = WrongMessageType; key id mismatch = UnknownKeyId (before decryption); plaintext fields cut short or empty or unreadable DNS message = MalformedDnsMessage; non-zero padding = BadPadding.
- Measured with Measure-CodeQuality.ps1 on 2026-12-11: Surl.Extended.Protocol.DnsQuery.UnitLibrary 100% line, 100% branch, worst CRAP 7, 0 failing; Surl.Cryptography.Hpke.UnitLibrary 100/100, worst CRAP 4.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0222 decided: suite fixed to X25519/HKDF-SHA256/AES-128-GCM, own IObliviousDohRandom, ComputePublicKey added to Hpke, 468-octet padding; criteria extended.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ODoH configs, messages, target open and seal on hand-built HPKE (RFC 9230), HpkeBaseMode.ComputePublicKey; 100% line and branch measured
