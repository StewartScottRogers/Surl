---
id: BL-2838
title: Add --named-pipe to Surl.Cli with its --aihelp facts (ADR-0217)
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2836]
touches: [Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.UnitTests, Application/Surl.Cli.Help.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2838 — Add --named-pipe to Surl.Cli with its --aihelp facts (ADR-0217)

## Goal

--named-pipe <name> is read, refused as ADR-0217 decisions 1 and 3 say (shared stream-endpoint check with --unix-socket, including conflict with --unix-socket), and has its --aihelp facts, listen-urls prose and examples.

## Context

Decided by ADR-0217 (Documentation/Planning/Decisions/ADR-0217-surl-listens-on-a-windows-named-pipe.md); source: Surly bug report item 8. Model: the --unix-socket code (ADR-0094).

## Acceptance criteria

- [x] The completeness tests of --aihelp pass; the refusals pass on every platform.

## Notes

- `StreamEndpointCombination` replaces `UnixSocketCombination` (one check for `--unix-socket`, `--abstract-unix-socket` and `--named-pipe`); `NamedPipeAddress.TryCreate` supplies the refusal reasons.
- Help category `surl`, as `--unix-socket` (the ADR also names `security`; recorded in BL-2839's Notes). `Surl.Mcp` `MembersWithoutPaths` gained `NamedPipe` (a name is not a path); `start_server`'s reach is BL-2840.
- Not done here, filed into BL-2839's Notes: the exit-45 and `*` examples, and the start wiring. The prose says plainly that the start does not yet bind the pipe.
- Added one example (a pipe with a Unix socket, exit 2) because every other one needs the status line.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. --named-pipe is read and refused as ADR-0217 decisions 1 and 3 say, on every platform, with its --aihelp facts, prose and an example; the start is wired by BL-2839
