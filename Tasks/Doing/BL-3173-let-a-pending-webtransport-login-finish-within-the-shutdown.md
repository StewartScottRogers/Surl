---
id: BL-3173
title: Let a pending WebTransport login finish within the shutdown grace, as the other hosts do
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3173 — Let a pending WebTransport login finish within the shutdown grace, as the other hosts do

## Goal

A WebTransport server shutting down with a grace period lets a login already being judged finish within it.

## Context

Found by BL-3127 by reading the code, with no test: a login pending when the shutdown drain starts is now cut at once and the log would show the stream reset on a cancellation error. First write a test that shows whether the other hosts really differ; if they do not, close this with that finding.

## Acceptance criteria

- [ ] A test shows a login pending at drain start is answered within the grace, with a test-side timeout, or the Notes say why this is not so for any host.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
