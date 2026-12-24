---
id: BL-2988
title: Let a drop fault cut a response part way on one path
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Cli.UnitLibrary/ConfiguredFaultReader.cs, Foundation/Surl.Core.UnitLibrary, Protocols/Http, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Testing.cs]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-2988 — Let a drop fault cut a response part way on one path

## Goal

A test can cut one event stream in the middle without cutting every other response.

## Context

Surly's report 2 (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Surl-bug-report.md). Reproduced on preview.32 on 2026-12-24: `--fault 'drop;stage=command;path=/orders;after-bytes=300;times=1'` is refused with `key after-bytes cannot be given with stage=command`, and without the stage with `key path cannot be given at stage accept`. `surl --aihelp http` tells people to use the first. `ConfiguredFaultReader` refuses both. Make the rule in the help work rather than taking it out of the help: the ADR that decided the refusal needs an amendment. Overlaps the uploads store task in `AiHelpProse.Http.cs`.

## Acceptance criteria

- [x] A test that failed before the fix cuts a response on the named path after n bytes sent and leaves another path whole, over HTTP/1.1, HTTP/2 and HTTP/3.
- [x] Every other protocol server either obeys such a rule or refuses it at the start with a message naming why; none accepts it and does nothing.
- [x] The command line, `Surl.Api`, `Surl.Mcp` and the control endpoint take the same rule.
- [x] The help, the manual and the ADR say what the rule does.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

- The rule: `drop;stage=command;after-bytes=<n>` cuts an `http` or `https` response after n body bytes, over HTTP/1.x (connection aborted), HTTP/2 and HTTP/3 (stream reset). Every other scheme refuses it. Recorded in ADR-0141 amendment 6.
- Tests failed first: HTTP/1.1 and HTTP/2 cut tests and 13 command-line tests. The HTTP/3 test passed before the fix until its assertion on the cut body text was added.
- Coverage measured with Measure-CodeQuality.ps1 on 2026-12-24: 100% line and branch, 0 failing members, for Surl.HttpServing, Surl.Protocol.Http, Surl.HttpMessage, Surl.Core, Surl.Protocol.Abstractions, Surl.Cli, Surl.Composition (all .UnitLibrary) and Surl.Api.
- `surl-mcp`'s add_fault adds through the same `Surl.Api` fault list; it has no cut test of its own.
- Built surl, with `--fault 'drop;stage=command;path=/orders;after-bytes=300;times=1'` and two 1000-byte files, against pinned upstream curl 8.21.0 (Windows): `/other` 200, 1000 bytes, exit 0; first `/orders` 200, 300 bytes, exit 56 (`Recv failure: Connection was reset`); second `/orders` 200, 1000 bytes, exit 0.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Implemented, measured and checked against pinned upstream curl.
- 2026-12-24: Doing -> Done. A command-stage drop with after-bytes cuts an http or https response; other schemes refuse it (ADR-0141 amendment 6).
