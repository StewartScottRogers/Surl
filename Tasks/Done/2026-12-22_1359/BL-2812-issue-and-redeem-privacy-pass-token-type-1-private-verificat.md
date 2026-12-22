---
id: BL-2812
title: Issue and redeem Privacy Pass token type 1 (private verification)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2750, BL-2810, BL-2811]
touches: [Protocols/Http/Surl.PrivacyPass.UnitLibrary, Protocols/Http/Surl.PrivacyPass.UnitTests, Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2812 — Issue and redeem Privacy Pass token type 1 (private verification)

## Goal

With `--privacy-pass-type 1`, the issuer lists a type 1 token key in its directory and answers a type 1 `TokenRequest` with a `TokenResponse` and proof, and the origin challenges for type 1 and accepts a valid unspent type 1 token.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18. Designed by ADR-0224 (BL-2745), decisions 6 and 9. Oracle: specification (ADR-0210). ADR-0224 decision 1 reserves `--privacy-pass-type <1|2>` (repeatable; absent means 2). Type 1 is privately verifiable (RFC 9578 section 5, RFC 9497 VOPRF P-384), so the origin needs the issuer's secret key: only an instance that is also the type 1 issuer is an origin for type 1 (`--privacy-pass-token-key` is refused with type 1). Type 1 needs its own issuer key (a `--privacy-pass-voprf-key` file of 48 hexadecimal bytes, or the seed, or random) and its key ID per RFC 9578. This task also names the options' grammar, `SurlServerOptions` members, `--aihelp` additions and the pin against upstream curl's generic options, and amends ADR-0224's Log if the type 1 text differs.

## Acceptance criteria

- [x] `Surl.PrivacyPass` reads and writes the type 1 `TokenRequest`, `TokenResponse`, `Token` and directory entry, and references `Surl.Cryptography.Voprf` (ADR-0002 row amended in the same diff).
- [x] A full type 1 issuance done in the test yields a token the origin accepts once, and refuses with the same named reasons as type 2 (tests).
- [x] `--privacy-pass-type`, its key option and refusals, the `SurlServerOptions` members and `start_server` arguments exist; the `auth` `--aihelp` topic covers type 1 (tests).
- [x] A conformance `Integration` case pins pinned upstream curl 8.21.0 posting a type 1 request and redeeming (recorded with `Record-CurlExchange.ps1`; never the Curl port).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Token type 1 (VOPRF P-384) issued and redeemed: library, Http issuer/origin, Cli, Composition, Api, aihelp, conformance case; all libraries 100/100
