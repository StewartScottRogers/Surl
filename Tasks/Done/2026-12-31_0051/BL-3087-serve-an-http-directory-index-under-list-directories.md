---
id: BL-3087
title: Serve an HTTP directory index under --list-directories
priority: Low
assignee: Claude
pipeline: protocol
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.Help.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3087 — Serve an HTTP directory index under --list-directories

## Goal

With `--list-directories`, HTTP answers a directory with an index of it.

## Context

ADR-0006 (about line 158) lists an HTTP directory index among what the option turns on; `/`, `/sub` and `/sub/` answer
`404`. `HttpProtocolServer.cs` says listing is a later task. Without the option the answer stays `404`.

## Acceptance criteria

- [x] With the option, `GET` of a directory with a trailing slash answers its index, names escaped, shown by a test.
- [x] With the option, a directory named without the slash is redirected to it.
- [x] Without the option both still answer `404`.
- [x] `--aihelp` and the ADR say what is served.
- [x] The library's coverage gates and the fast tests pass.

## Notes

Index format and redirect: ADR-0006 Amendment 10. `touches` grew to the help texts (the `http` help category now lists
`--list-directories`, `--aihelp http` and `content`, the manual's HTTP OPTIONS) and the ADR. The redirect was recorded
from pinned curl 8.21.0 (`Fixtures/directory-redirect-followed`).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Under --list-directories HTTP answers a directory with an HTML index, redirects one named without its slash, and stays 404 without the option (ADR-0006 Amendment 10).
