---
id: BL-3133
title: End a fault rule's delay on an HTTP server HTTP/3 stream when the client resets it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3133 — End a fault rule's delay on an HTTP server HTTP/3 stream when the client resets it

## Goal

A fault rule's delay on an HTTP server HTTP/3 stream ends when the client resets that stream.

## Context

The HTTP server holds a command-stage delay under the connection's token. Use `Http3RequestStream.UntilClientAbandonsAsync` (BL-3123) for the delay alone; the login must stay on the exchange's token, so do not replace the token given to `AnswerAsync`.

## Acceptance criteria

- [ ] A test resets a delayed stream and sees its handler end, with a test-side timeout.
- [ ] A login being judged is not cancelled by the reset.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
