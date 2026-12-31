---
id: BL-3100
title: Decide how surl serves Encrypted Client Hello
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0240-how-surl-serves-encrypted-client-hello.md, Documentation/Planning/Decisions/README.md, Cryptography/Surl.Tls13.UnitTests/Fixtures/Ech]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3100 — Decide how surl serves Encrypted Client Hello

## Goal

ADR-0240 says how `surl` serves Encrypted Client Hello, so BL-3101 to BL-3107 can be built without a question.

## Context

Part of BL-3089. `curl --ech hard --ech ecl:<config>` over `https` exits 101; `--ech grease` works. Specification: ECH
(draft-ietf-tls-esni, or the RFC it became; record which). Hand-built parts: `Surl.Tls13` (the server handshake),
`Surl.Cryptography.Hpke` (X25519, HKDF-SHA256, AES-128-GCM or ChaCha20-Poly1305), `ServerTlsHandshake` in
`Surl.Networking` (`SslStream` has no ECH). Upstream: https://curl.se/docs/manpage.html `--ech`, curl 8.21.0, the static
pinned build. Record its ClientHello with `Record-CurlExchange.ps1` and keep it under `Surl.Tls13.UnitTests/Fixtures/Ech`
with the throwaway test key it was made for.

## Acceptance criteria

- [x] The ADR names the options, the key file format, whether `surl` can make a throwaway ECH key for a test, and how a test gets the `ECHConfigList` to hand curl.
- [x] It says what happens to a GREASE or unknown-`config_id` offer, when `retry_configs` is sent, which certificate the public name gets, and how HelloRetryRequest is handled.
- [x] It says which listeners serve ECH (implicit TLS, `STARTTLS`, QUIC, DTLS), what a test sees of inner and outer names, and which `SurlExitCode` a bad key file returns.
- [x] It records that `Surl.Tls13` and `Surl.Networking` reference `Surl.Cryptography.Hpke`, and names any suite or KEM HPKE still lacks.
- [x] Recorded ClientHello fixtures from curl 8.21.0 for `--ech hard` and `--ech grease` are committed, and the ADR is marked "Decided by Claude under Stewart's delegation" and indexed.
- [x] Anything it decides that BL-3101 to BL-3107 do not cover is filed as a new task.

## Notes

- ADR-0240 records the decisions. Specification: RFC 9849; key files: RFC 9934.
- Fixtures recorded 2026-12-30 with the static 8.21.0 build; Record-CurlExchange.ps1 needed no change.
  `Surl.Cryptography.Hpke` opens the recorded `--ech hard` payload with the fixture key (checked with a
  throwaway file-based app). The key is a throwaway test key.
- Also touched, outside `touches`: `Surl.Tls13.UnitTests.csproj` embeds `Fixtures\Ech\*.pem`, and ADR-0002
  gained the amendment line. Fixtures are embedded by file name (`ech-config-list.bin`,
  `throwaway-test-ech-key.pem`, `static-8.21.0-win-ech-hard.bin`, `static-8.21.0-win-ech-grease.bin`).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. ADR-0240 decides how surl serves Encrypted Client Hello, with recorded curl 8.21.0 fixtures
