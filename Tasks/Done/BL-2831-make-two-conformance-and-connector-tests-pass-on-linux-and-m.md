---
id: BL-2831
title: Make two conformance and connector tests pass on Linux and macOS
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlGetsAnOAuth2TokenFromSurlTests.cs, Application/Surl.Composition.UnitTests/TlsClientLdapDirectoryConnectorTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2831 — Make two conformance and connector tests pass on Linux and macOS

## Goal

CI run 48895341388 passes on Linux and macOS.

## Context

Linux curl negotiates HTTP/2 by ALPN (ADR-0081); macOS can report an unused loopback port as Unreachable.

## Acceptance criteria

- [x] The wrong-secret OAuth2 test accepts HTTP/1.1 or HTTP/2 and header-name case; the macOS connector test accepts Refused, TimedOut or Unreachable. Fast suite and warnaserror build green on Windows.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Linux HTTP/2 status line and macOS unreachable connect accepted
