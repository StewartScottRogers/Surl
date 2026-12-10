---
id: BL-2540
title: Let a custom protocol server declare implicit TLS
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Api/SurlProtocolServer.cs, Application/Surl.Api/README.md, Application/Surl.Api.UnitTests, Application/Surl.Composition.UnitLibrary/ServerTlsComposition.cs, Application/Surl.Composition.UnitLibrary/AdditionalProtocolServer.cs, Application/Surl.Composition.UnitTests]
requirement: none
created: 2026-12-10
completed:
---
# BL-2540 — Let a custom protocol server declare implicit TLS

## Goal

A test's own protocol server added through `Surl.Api` can be served over TLS from the first byte (`echos://`), so
TLS-dependent client code can use the extension point.

## Context

From the 2026-12-10 stand-in fitness audit (code reading, listen-URL parser not traced): `SurlProtocolServer` carries
only `Scheme`, `Create` and `FitsErrorReply`; implicit-TLS and upgrade schemes are hard-coded sets in
`ServerTlsComposition.cs:~40-63` and `TlsSchemes`. Confirm the gap in code first; if it does not hold, record that and
close the task.

## Acceptance criteria

- [ ] The Log confirms the gap from the code (listen-URL parsing and TLS composition traced).
- [ ] `SurlProtocolServer` can declare its scheme implicit-TLS; a `Surl.Api` test serves a custom `echos` server over a
      self-signed certificate and a TLS client completes an exchange.
- [ ] The "add only" rule still refuses a built-in scheme; the README documents the member.
- [ ] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Created by the coordinator from the stand-in fitness audit (gap G7).
- 2026-12-10: Backlog -> Doing.
