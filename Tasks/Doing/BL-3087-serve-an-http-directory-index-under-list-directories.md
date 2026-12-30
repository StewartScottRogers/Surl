---
id: BL-3087
title: Serve an HTTP directory index under --list-directories
priority: Low
assignee: Claude
pipeline: protocol
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3087 — Serve an HTTP directory index under --list-directories

## Goal

With `--list-directories`, HTTP answers a directory with an index of it.

## Context

ADR-0006 (about line 158) lists an HTTP directory index among what the option turns on; `/`, `/sub` and `/sub/` answer
`404`. `HttpProtocolServer.cs` says listing is a later task. Without the option the answer stays `404`.

## Acceptance criteria

- [ ] With the option, `GET` of a directory with a trailing slash answers its index, names escaped, shown by a test.
- [ ] With the option, a directory named without the slash is redirected to it.
- [ ] Without the option both still answer `404`.
- [ ] `--aihelp` and the ADR say what is served.
- [ ] The library's coverage gates and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
