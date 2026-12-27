---
id: BL-3038
title: Show pinned upstream curl uploading to S3 and reading the object back over other protocols
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/StandInObjectStoreRecipeTests.cs, Documentation/Wiki/Surl-As-A-Stand-In.md]
requirement: none
created: 2026-12-26
completed: 2026-12-26
---
# BL-3038 — Show pinned upstream curl uploading to S3 and reading the object back over other protocols

## Goal

A recipe test shows Surl standing in for an object store: pinned upstream curl uploads with `--aws-sigv4`, and the same file
is read back over other protocols of the same instance.

## Context

The S3 server serves the content store HTTP and FTP share (`ComposeAsync_S3BesideFtpAndHttp_HandsAllThreeOneAndTheSameContentStore`),
but no test in `Surl.Conformance.UnitTests` sends an S3 request with pinned upstream curl, and the wiki's Recipes section has
no object store entry (checked 2026-12-26). Upstream curl has no `s3` scheme: it signs an ordinary HTTP request with
`--aws-sigv4`. S3 is an extended server, so its own specification judges it (ADR-0083); curl here is an ordinary client.

## Acceptance criteria

- [x] `StandInObjectStoreRecipeTests` uploads an object with pinned upstream curl and `--aws-sigv4`, then reads the same bytes over HTTP and over FTP or SFTP from the same instance.
- [x] It fetches over S3 a file uploaded over FTP or SFTP, and byte-compares it.
- [x] A wrong secret key is refused with the S3 error the specification names, and nothing is stored.
- [x] The wiki's Recipes section names the tests and shows the commands, run as written.

## Notes

- `StandInObjectStoreRecipeTests` (3 `Integration` tests) passed on Windows with the pinned reference curl 8.21.0; no production change.
- Objects put over S3 are read back over HTTP, FTP and SFTP; a file put over FTP is fetched over S3 (HTTPS, `--self-signed`, `-k`).
- A wrong secret is `403 SignatureDoesNotMatch` (ADR-0108 decision 4.3) and the key stays `404` over HTTP.
- The wiki commands were run as written (from Git Bash, `surl` as the built `surl.dll`, `curl` as the pinned build). Linux and macOS not run here.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Recipe tests and wiki entry written; 3 of 3 pass with the pinned curl.
- 2026-12-26: Doing -> Done. A recipe test and wiki entry show pinned upstream curl using Surl as an object store over S3, HTTP, FTP and SFTP
