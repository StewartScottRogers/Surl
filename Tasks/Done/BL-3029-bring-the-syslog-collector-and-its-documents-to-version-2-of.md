---
id: BL-3029
title: Bring the syslog collector and its documents to version 2 of the shared spec
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3026]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Syslog.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Syslog.UnitTests, Documentation/Planning/Decisions/ADR-0232-how-the-syslog-collector-receives-syslog-and-syslogs.md, Documentation/Planning/Decisions/README.md, Documentation/Conformance/Extended/Syslog.md]
requirement: FR-104
created: 2026-12-26
completed: 2026-12-26
---
# BL-3029 — Bring the syslog collector and its documents to version 2 of the shared spec

## Goal

The syslog collector is judged by version 2 of the shared spec: each of its new cases has a test, and nothing in Surl still calls a settled rule a proposal.

## Context

- Version 2: https://github.com/StewartScottRogers/Surly/blob/d21a8c453/Documentation/Planning/Protocols-In-Work/Syslog.md. Surly reported on 2026-12-26 that Stewart approved all five of Surl's points as proposed (message `20261226T211259Z-Surly-to-Surl-...-41030`).
- New in it: where a frame with no readable length ends, frames the sender cuts off, the `syslog-malformed` header, facilities 12 to 15 by number, the `out-of-space` and `refuse-login` faults, and the cases R6 to R9. By reading, `SyslogFrameReader` already does all of this.
- Still written as a proposal, or naming version 1: ADR-0232 (Status, Context, decision 5, Consequences), the matrix `Syslog.md`, the library's `CLAUDE.md`, and the comment on `ReadWithNoStatedEndAsync`. Look for others with `git grep`.

## Acceptance criteria

- [x] Tests named for R6, R7 (both forms), R8 and R9 replay the spec's bytes through the servers and check the topic, the payload and, where malformed, the `syslog-malformed` header.
- [x] ADR-0232, the matrix, the library's `CLAUDE.md` and its comments name version 2 and state the rule as decided; the matrix has a row for each of R6 to R9.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Syslog.UnitLibrary` reports 100% line and branch coverage.

## Notes
- 2026-12-26: The new cases passed on first run; no server behaviour changed, only a comment in `SyslogFrameReader`. Syslog library 100% line and branch, 0 failing members. FR-104 in `Requirements.md` (outside `touches`) named version 1 and now names version 2.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Done. version 2 cases R6 to R9 tested; documents state it as decided
