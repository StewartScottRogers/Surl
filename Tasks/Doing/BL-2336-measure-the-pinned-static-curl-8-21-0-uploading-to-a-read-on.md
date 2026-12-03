---
id: BL-2336
title: Measure the pinned static curl 8.21.0 uploading to a read-only file over HTTP and SMB
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2325, BL-2330, BL-2335]
touches: [Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-03
completed:
---
# BL-2336 — Measure the pinned static curl 8.21.0 uploading to a read-only file over HTTP and SMB

## Goal

`UpstreamCurlUploadsToAReadOnlyFileOnSurlTests` (from BL-2335) gains tests that run pinned curl 8.21.0 uploading to a read-only file over HTTP/1.1, HTTP/2, HTTP/3 and SMB and pin each answer: `403` with exit 0 for the three HTTP versions (and exit 22 with `--fail`), exit 9 for SMB, the file unchanged every time.

## Context

The 2026-12-03 audit (HEAD a5f4b331f) found HTTP/1.1 reset (curl exit 56), HTTP/2 and HTTP/3
hanging, and SMB reset (exit 56). BL-2325 and BL-2330 fix the server. HTTP/1.1 runs with the
reference build `C:\Program Files\Git\mingw64\bin\curl.exe` (SHA-256 `0E773709...8778`);
HTTP/2, HTTP/3 and SMB need the pinned supplementary static build
`C:\UpstreamCurl\static-curl-8.21.0-windows-x86_64\curl.exe` (ADR-0030 for SMB; find the h2/h3
locator the existing HTTP/2 and HTTP/3 conformance tests use, e.g. `UpstreamCurlLocator.LocateForProtocol`).
Model SMB on `UpstreamCurlTransfersFilesWithSurlOverSmbTests.cs`. Each test is `Assert.Inconclusive`
where the platform pins no build with the protocol. Depends on BL-2335 because it extends that class.

Stand-in: none of Surl's surface changes; this is evidence.

## Acceptance criteria

- [ ] Tests exist for `http` (HTTP/1.1, `-T`), `http` with `--http2-prior-knowledge`, `https` with `--http3-only` (self-signed listener, `-k`) and `smb` (`-T`, `-u`), each asserting curl's exit code (0 for HTTP with `-w '%{http_code}'` giving `403`, 22 for HTTP/1.1 with `--fail`, 9 for SMB) and the file's bytes unchanged.
- [ ] Each test has a writable-file twin that exits 0 with the upload stored.
- [ ] No test hangs: each curl run has `--max-time 20`, and a timeout fails the test with curl's output.
- [ ] The tests pass on Windows with both pinned builds; the run's date and both SHA-256s are written in the Notes; `dotnet build Conformance/Surl.Conformance.UnitTests -warnaserror` is clean.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
