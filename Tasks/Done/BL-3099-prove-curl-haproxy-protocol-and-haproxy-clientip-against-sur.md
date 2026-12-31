---
id: BL-3099
title: Prove curl --haproxy-protocol and --haproxy-clientip against surl
priority: Low
assignee: Claude
pipeline: direct
depends-on: [BL-3098]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlSendsProxyProtocolHeadersToSurlTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3099 — Prove curl --haproxy-protocol and --haproxy-clientip against surl

## Goal

Pinned upstream curl 8.21.0 completes transfers against `surl` with `--haproxy-protocol` and `--haproxy-clientip`.

## Context

Part of BL-3088, last part. New file `UpstreamCurlSendsProxyProtocolHeadersToSurlTests.cs`, `TestCategory=Integration`,
pinned build only. The four failures BL-3088 named are the cases. A product defect found here is filed as a new task.

## Acceptance criteria

- [x] With the option, `--haproxy-protocol` exits 0 over `http`, `https`, `ftp` and `smtp`.
- [x] With the option, `--haproxy-clientip 192.0.2.1` exits 0 over `http` and `surl`'s log or events show `192.0.2.1`.
- [x] Without the option, the `http` case still gets `400`.
- [x] The tests in the new file pass with `dotnet test` on Windows, and the curl version and hash are those of `UpstreamCurlBuilds.json`.

## Notes

- Six cases, all exit 0 on win-x64 with the pinned reference curl 8.21.0; no product defect found. Without the option curl exits 0 and reads `400` (no `-f`).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Pinned curl 8.21.0 completes --haproxy-protocol and --haproxy-clientip transfers against surl; six integration tests.
