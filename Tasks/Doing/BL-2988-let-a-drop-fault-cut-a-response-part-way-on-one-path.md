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
completed:
---
# BL-2988 — Let a drop fault cut a response part way on one path

## Goal

A test can cut one event stream in the middle without cutting every other response.

## Context

Surly's report 2 (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Surl-bug-report.md). Reproduced on preview.32 on 2026-12-24: `--fault 'drop;stage=command;path=/orders;after-bytes=300;times=1'` is refused with `key after-bytes cannot be given with stage=command`, and without the stage with `key path cannot be given at stage accept`. `surl --aihelp http` tells people to use the first. `ConfiguredFaultReader` refuses both. Make the rule in the help work rather than taking it out of the help: the ADR that decided the refusal needs an amendment. Overlaps the uploads store task in `AiHelpProse.Http.cs`.

## Acceptance criteria

- [ ] A test that failed before the fix cuts a response on the named path after n bytes sent and leaves another path whole, over HTTP/1.1, HTTP/2 and HTTP/3.
- [ ] Every other protocol server either obeys such a rule or refuses it at the start with a message naming why; none accepts it and does nothing.
- [ ] The command line, `Surl.Api`, `Surl.Mcp` and the control endpoint take the same rule.
- [ ] The help, the manual and the ADR say what the rule does.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
