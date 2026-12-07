---
id: BL-2456
title: Amend ADR-0004 section 8 and restate NFR-001 for fast tests on loopback sockets
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0004-the-listener-seam-and-the-exchange-context.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md]
requirement: NFR-001
created: 2026-12-07
completed: 2026-12-07
---
# BL-2456 — Amend ADR-0004 section 8 and restate NFR-001 for fast tests on loopback sockets

## Goal

ADR-0004 section 8 and NFR-001 state the test rule Stewart set on 2026-12-07: fast tests may
open loopback sockets and use their own temp directory, and only a few `Surl.Networking`
members stay excluded from coverage.

## Context

Stewart changed the rule on 2026-12-07 (`.claude/rules/testing.md`, commit 8d7c1bfc3): a test
is `Integration` when it starts a process, asks real DNS, reads or writes outside its own temp
directory, or is slow; a loopback socket test is a fast test. `Product-Overview.md` success
criterion 3 and the glossary already say so. Two documents still state the old rule:

- `Documentation/Planning/Decisions/ADR-0004-the-listener-seam-and-the-exchange-context.md:355`
  - "The fast tests open no socket"; line 361 onwards says only socket-calling members are
  excluded and line 367 that "The excluded members are exercised by `[TestCategory("Integration")]`
  tests". After BL-2401 the members of `TcpConnectionListener` and `SocketTransportControl` are
  fast-tested on `127.0.0.1` port 0, and only six exclusions remain in
  `Foundation/Surl.Networking.UnitLibrary` (`TcpConnectionListener`, `SocketTransportControl`,
  `SocketDataConnectionSockets`, three in `UnixSocketConnectionListener`); see
  `Foundation/Surl.Networking.UnitLibrary/CLAUDE.md`, "What is here".
- `Documentation/Product/Requirements.md:136` - NFR-001's target says the fast run "opens 0
  sockets", while `Product-Overview.md:1068` (the success criterion it cites) now says "no
  socket opened beyond loopback and no process started".

An accepted ADR is not rewritten: add an amendment in the shape of the existing amendments
(ADR-0006's are a model), marked "Decided by Stewart, 2026-12-07".

## Acceptance criteria

- [x] ADR-0004 has a new amendment, dated 2026-12-07, stating that fast tests may bind and
      connect on loopback (port 0) and use their own temp directory, that a member those tests
      reach is not excluded from coverage, and naming which members remain excluded and why
      (citing `Surl.Networking.UnitLibrary/CLAUDE.md` rather than repeating its list).
- [x] Section 8's original text is unchanged, and a one-line note under its heading points to
      the amendment.
- [x] `Documentation/Planning/Decisions/README.md`'s ADR-0004 row status names the amendment.
- [x] NFR-001's target in `Requirements.md` reads as success criterion 3 now does (no socket
      beyond loopback, no process started), with no "opens 0 sockets".
- [x] `grep -n "open no socket\|opens 0 sockets" Documentation/Product/Requirements.md` finds
      nothing.

## Notes

Found by the align-and-document audit of 2026-12-07 (changes since 2026-12-05).

## Log

- 2026-12-07: Created.
- 2026-12-07: Backlog -> Doing.
- 2026-12-07: Doing -> Done. ADR-0004 Amendment 1, README row and NFR-001 state the loopback fast-test rule
