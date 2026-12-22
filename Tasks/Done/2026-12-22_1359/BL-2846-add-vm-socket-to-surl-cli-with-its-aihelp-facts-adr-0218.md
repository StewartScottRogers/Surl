---
id: BL-2846
title: Add --vm-socket to Surl.Cli with its --aihelp facts (ADR-0218)
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2844]
touches: [Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.UnitTests, Application/Surl.Cli.Help.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2846 — Add --vm-socket to Surl.Cli with its --aihelp facts (ADR-0218)

## Goal

--vm-socket <endpoint> is read, validated and paired as ADR-0218 decisions 1 and 2 say, with the any-form warning and its --aihelp facts and listen-urls prose (including the registry registration snippet and the examples refused off the platform with exit 45).

## Context

Decided by ADR-0218 (Documentation/Planning/Decisions/ADR-0218-surl-listens-on-a-hyper-v-socket-or-a-vsock.md); source: Surly bug report item 9. Model: BL-2836 to BL-2841 (ADR-0217) and the --unix-socket code (ADR-0094).

## Acceptance criteria

- [x] OptionArgumentType, both categories, AiHelpExamples and the topic text are present and the completeness tests pass; refused with --unix-socket, --abstract-unix-socket, --named-pipe, --proxy, UDP schemes and --http3 (fast tests on all platforms); coverage and complexity gates hold.

## Notes

- Parsed only: composition (binding, exit 45, any-form warning) is BL-2847. Measure-CodeQuality -Library Surl.Cli.UnitLibrary,Surl.Cli.Help.UnitLibrary: 0 failing members (100% line, 100% branch, CA1502 <= 10, CRAP <= 30).
## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. surl --vm-socket is read, validated and paired on every platform with its --aihelp facts; binding and the any-form warning are BL-2847's
