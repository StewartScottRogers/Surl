---
id: BL-3107
title: Prove curl --ech hard against surl
priority: Low
assignee: Claude
pipeline: direct
depends-on: [BL-3106]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlUsesEncryptedClientHelloWithSurlTests.cs, Conformance/Surl.Conformance.UnitTests/TestCertificateAuthority.cs, Documentation/Planning/Decisions/ADR-0240-how-surl-serves-encrypted-client-hello.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3107 — Prove curl --ech hard against surl

## Goal

Pinned upstream curl 8.21.0 completes `--ech hard` against `surl`.

## Context

Part of BL-3089, last part. New file `UpstreamCurlUsesEncryptedClientHelloWithSurlTests.cs`, `TestCategory=Integration`,
using the pinned build with the `ECH` feature (the static one). A product defect found here is filed as a new task.

## Acceptance criteria

- [x] `--ech hard --ech ecl:<the config surl reports>` over `https` exits 0 and receives the file.
- [x] A stale configuration with `--ech hard` exits 101, and `--ech grease` exits 0.
- [x] A case that forces a HelloRetryRequest (`--curves`) exits 0, or the test file says why curl cannot be made to need one.
- [x] The tests in the new file pass with `dotnet test` on Windows.

## Notes

- No product defect found. Windows x64 static 8.21.0 build: accepted 0, stale 101, grease 0, HelloRetryRequest 0.
- `TestCertificateAuthority`'s server certificate now also names `inner.test`, so curl verifies an accepted offer (`status is succeeded`).
- The HelloRetryRequest is forced with `--curves ffdhe4096:x25519`; the test counts the two ServerHellos.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Pinned upstream curl completes --ech hard against surl, also through a HelloRetryRequest; stale list exits 101, grease 0
