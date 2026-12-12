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
completed:
---
# BL-2838 — Add --named-pipe to Surl.Cli with its --aihelp facts (ADR-0217)

## Goal

--named-pipe <name> is read, refused as ADR-0217 decisions 1 and 3 say (shared stream-endpoint check with --unix-socket, including conflict with --unix-socket), and has its --aihelp facts, listen-urls prose and examples.

## Context

Decided by ADR-0217 (Documentation/Planning/Decisions/ADR-0217-surl-listens-on-a-windows-named-pipe.md); source: Surly bug report item 8. Model: the --unix-socket code (ADR-0094).

## Acceptance criteria

- [ ] The completeness tests of --aihelp pass; the refusals pass on every platform.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
