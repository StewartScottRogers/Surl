---
id: BL-2854
title: Settle the ODoH key_id input, response salt and Q_plain against RFC 9230's text, amend ADR-0222 and fix the code
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0222-the-dns-server-answers-oblivious-dns-over-https.md, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary/ObliviousDohConfigs.cs, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary/ObliviousDohTarget.cs, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary/ObliviousDohPlaintext.cs, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary/CLAUDE.md, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests/ObliviousDohConfigsTests.cs, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests/ObliviousDohTargetTests.cs, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests/ObliviousDohTestClient.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2854 — Settle the ODoH key_id input, response salt and Q_plain against RFC 9230's text, amend ADR-0222 and fix the code

## Goal

ADR-0222, `Surl.Extended.Protocol.DnsQuery`'s ODoH code and its tests agree with RFC 9230's own text on three points:
- what `key_id` is computed over;
- how the response salt is built;
- what `Q_plain` is in the response key derivation.

## Context

- BL-2731 (Done) built `ObliviousDohConfigs`, `ObliviousDohMessage`, `ObliviousDohPlaintext` and `ObliviousDohTarget` in `Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary`. Its tests seal queries with `ObliviousDohTestClient`, written from the RFC's steps. BL-2731 read RFC 9230 only through a summarising fetch tool, and its `## Notes` record three open points:
  1. **key_id input.** `ObliviousDohConfigs.ComputeKeyId` is `Expand(Extract("", contents), "odoh key id", 32)` over the `ObliviousDoHConfigContents`, as BL-2731 read section 6.1. ADR-0222 decision 2 says "over the serialized `ObliviousDoHConfig`", and so did BL-2731's own wording. The library's `CLAUDE.md` (the "Oblivious DoH cryptography" paragraph) records the difference.
  2. **Response salt.** ADR-0222 says salt is `Q_plain || len(resp_nonce) || resp_nonce`, with a two-byte length. This has not been checked against the RFC text.
  3. **Q_plain.** This is the whole padded `ObliviousDoHMessagePlaintext` structure (`dns_message` and `padding`, each with its length prefix) or something less. This has not been checked either.
- The oracle is RFC 9230's verbatim text, not a summary: https://www.rfc-editor.org/rfc/rfc9230.txt, sections 6.1, 6.2, 6.3 and 7, and any errata at https://www.rfc-editor.org/errata/rfc9230. ODoH is an extended server (ADR-0083), so the Curl port is never evidence. A reference implementation can be cited as a second reading, but never instead of the RFC.
- If the code is wrong, `ObliviousDohTestClient` is probably wrong the same way, because both were written from the same summary. Fix both, and pin at least one test vector that is not computed by the code under test (a hex constant worked by hand from the RFC's steps, or the RFC's own test vectors if it has any).
- BL-2732 to BL-2737 (Backlog) build on this code. Any of them that lands first keeps working, because this task changes only bytes, not types.

## Acceptance criteria

- [ ] `## Notes` quotes the RFC 9230 sentences or pseudocode lines that settle each of the three points. Each is quoted verbatim, with its section number and the URL it was read from.
- [ ] ADR-0222 gains an amendment, "Decided by Claude under Stewart's delegation", that states the right reading of all three points. Decision 2's and decision 3's wording is corrected or marked as amended.
- [ ] Where the code disagreed, `ObliviousDohConfigs`, `ObliviousDohTarget` or `ObliviousDohPlaintext` is fixed, and `ObliviousDohTestClient` with it. Where it agreed, no production file changes and `## Notes` says so.
- [ ] `ObliviousDohConfigsTests` pins `key_id` for a fixed public key as a hex constant worked from the RFC's steps. `ObliviousDohTargetTests` pins a sealed response's bytes for fixed inputs and a seeded `SeededObliviousDohRandom`.
- [ ] The library's `CLAUDE.md` "Oblivious DoH cryptography" paragraph states what the code now does and no longer mentions a deviation.
- [ ] `dotnet build Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests -warnaserror` is clean, the fast tests pass, and `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.DnsQuery.UnitLibrary` reports 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
