---
id: BL-2576
title: Decide how one check proves no server tells a peer a local path, error text, user name or version (NFR-019)
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0207-the-cross-server-check-of-what-a-peer-may-learn.md]
requirement: NFR-019
created: 2026-12-10
completed: 2026-12-10
---
# BL-2576 — Decide how one check proves no server tells a peer a local path, error text, user name or version (NFR-019)

## Goal

ADR-0207 decides what the cross-server check NFR-019 waits on is, where it lives and how it fails for a server added later, and the tasks that build it are on the board.

## Context

`Documentation/Product/Requirements.md`, NFR-019 ("What a peer may learn"), is `Draft [waits on a check across every server, which does not exist]`. Its target comes from ADR-0006 section 3 and Amendment 9 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`): no local path, exception message or type, stack trace, operating-system error text or user name in any byte sent to a peer; no version of surl, .NET or the operating system, except MCP `serverInfo.version` and the protocol-semantics constants in Amendment 9 decision 2's table (NATS `INFO`, Redis `HELLO`, Azure `x-ms-version`).

The coordinator decided on 2026-12-10, under Stewart's delegation ("do what a complete mate needs"), that this check is built. The design is still open, so this task decides it. Record the ADR as "Decided by Claude under Stewart's delegation". No upstream curl behaviour is involved: the question is what surl sends, not what curl does. If the ADR cites anything about a curl client, take it from curl 8.21.0's own documentation and never from the Curl port (ADR-0003).

There is a precedent for a check that spans every server. `Application/Surl.Composition.UnitTests/LimitRefusalWriteDeadlineCoverageTests.cs` (NFR-017) holds a table. In it, every scheme of `ProtocolServerRegistrations.Original` and `ExtendedProtocolServers.Registrations` names the test classes that prove its rule, the reason it needs none, or the task that adds one, so a server added later fails the test until it gets a row. `Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs` is a second, structural example. The ADR weighs at least these options:
- a coverage table like NFR-017's, with each scheme naming tests that drive its failure paths and assert the bytes sent;
- a dynamic check that runs every composed server with a planted path, user name and exception message and scans the bytes sent to the peer;
- a source-level check over `Protocols/` and `Foundation/` for writes of `Exception.Message`, `Environment.Version`, `RuntimeInformation`, `Environment.UserName`, `Environment.OSVersion` and the like into bytes bound for a peer.

It also decides whether the verbose log, which is the operator's (section 3, last bullet), is in scope. It is not a peer, so the expected answer is no, and the ADR says so.

Stand-in aspect: none directly. The check is a build-time and unit-test guard, with no store, event stream, seed, reset or fault. The ADR says whether a test's own protocol servers (`SurlServerOptions`) are held to it. They are not surl's code, so the expected answer is no, stated.

## Acceptance criteria

- [x] `Documentation/Planning/Decisions/ADR-0207-the-cross-server-check-of-what-a-peer-may-learn.md` exists, is marked "Decided by Claude under Stewart's delegation", names NFR-019 and ADR-0006 section 3 and Amendment 9, and lists the options above with why each was chosen or rejected.
- [x] The ADR names the project and test class or classes that will hold the check, and how a server registered later makes it fail until the server is covered.
- [x] The ADR says how the check handles Amendment 9's allowed versions and the MCP `serverInfo.version` exception without an allow-list that a new server could join silently.
- [x] The ADR states whether the verbose log and a test's own protocol servers are in scope.
- [x] The tasks that build the check are filed with `task-board.ps1 new` and listed in the ADR. Each follows `.claude/agents/task-planner.md` step 3: at most two projects, about 300 lines of production code, six acceptance criteria, and one protocol family per task where the work repeats per server. The last one moves NFR-019's status in `Requirements.md` from `Draft` to `Enforced by` the check. Every one names this task in `depends-on` and names files, not hot projects, in `touches`.
- [x] No production or test code is changed by this task.

## Notes

Decided in ADR-0207: layer 1 catch-scoped source scan, layer 2 NFR-017-style per-scheme table with planted secrets. Build tasks BL-2577 to BL-2585 (BL-2584 last).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. ADR-0207 decides the two-layer cross-server check of what a peer may learn; build tasks BL-2577 to BL-2585 filed
