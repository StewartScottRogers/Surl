---
id: BL-3219
title: Write the Azure extended-client tests' az URLs path-style for Curl port b2557fd
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.CurlPort.UnitTests, Documentation/Conformance/CurlPort]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3219 — Write the Azure extended-client tests' az URLs path-style for Curl port b2557fd

## Goal

The extended-client tests that reach `surl az://` pass with the pinned port client at `b2557fd`.

## Context

Found by BL-3215: at `b2557fd` the port reads an `az://` URL on an IP address as path-style, `az://<ip>/<account>/<container>/<blob>`, so four tests' URLs are stale. Surl reads the first segment as an account only when it is a named account (ADR-0109 decision 2), so `surl` needs `--user <account>:<secret>` too. See `Documentation/Conformance/CurlPort/Extended.md`, `CurlPortClientTransfersBlobsAndFilesWithSurlOverAzureTests` and `CurlPortClientReadsFilesSharedAcrossSurlProtocolsTests`.

## Acceptance criteria

- [x] Every `az://` URL in the two test classes is path-style with a named account, the four failing tests pass on `win-x64`, and the refused-without-a-credential test still asserts a refusal.
- [x] `Extended.md` and the CurlPort `README.md` state the new result.

## Notes

- All 7 `az://` URLs in the two classes are path-style with account `devacct` (test password, given to `surl` with `--user`). The
  11 tests of the two classes passed on `win-x64` with 0 skipped, then all 145 extended-client tests passed.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. The az extended-client tests use path-style URLs with a named account; all 145 extended-client tests pass on win-x64.
