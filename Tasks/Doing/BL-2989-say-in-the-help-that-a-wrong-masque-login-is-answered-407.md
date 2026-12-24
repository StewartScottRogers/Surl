---
id: BL-2989
title: Say in the help that a wrong MASQUE login is answered 407
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Masque.cs, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary]
requirement: none
created: 2026-12-24
completed:
---
# BL-2989 — Say in the help that a wrong MASQUE login is answered 407

## Goal

The help and the server agree on what a wrong MASQUE proxy login gets.

## Context

Surly's report 3 (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Surl-bug-report.md). Reproduced on preview.32 on 2026-12-24 over the HTTP/1.1 upgrade: a wrong password gets 407 and the right one 101, while `surl --aihelp masque` says a wrong one gets 403. RFC 9110 section 15.5.8 and surl's other HTTP proxy point to 407, so the help is expected to change; check the ADR and the HTTP/2 and HTTP/3 forms first.

## Acceptance criteria

- [ ] Tests pin what a wrong login gets over HTTP/1.1, HTTP/2 and HTTP/3.
- [ ] The help, the manual and the ADR say the same as the tests.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
