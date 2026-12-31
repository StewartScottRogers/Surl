---
id: BL-3107
title: Prove curl --ech hard against surl
priority: Low
assignee: Claude
pipeline: direct
depends-on: [BL-3106]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlUsesEncryptedClientHelloWithSurlTests.cs]
requirement: none
created: 2026-12-30
completed:
---
# BL-3107 — Prove curl --ech hard against surl

## Goal

Pinned upstream curl 8.21.0 completes `--ech hard` against `surl`.

## Context

Part of BL-3089, last part. New file `UpstreamCurlUsesEncryptedClientHelloWithSurlTests.cs`, `TestCategory=Integration`,
using the pinned build with the `ECH` feature (the static one). A product defect found here is filed as a new task.

## Acceptance criteria

- [ ] `--ech hard --ech ecl:<the config surl reports>` over `https` exits 0 and receives the file.
- [ ] A stale configuration with `--ech hard` exits 101, and `--ech grease` exits 0.
- [ ] A case that forces a HelloRetryRequest (`--curves`) exits 0, or the test file says why curl cannot be made to need one.
- [ ] The tests in the new file pass with `dotnet test` on Windows.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
