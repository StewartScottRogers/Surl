---
id: BL-2577
title: Build the source scan that finds a peer-bound write of a path, exception text, user name or version (NFR-019, ADR-0207 layer 1)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2576]
touches: [Foundation/Surl.Protocol.Abstractions.UnitTests/PeerDisclosureSourceScanTests.cs]
requirement: NFR-019
created: 2026-12-10
completed: 2026-12-10
---
# BL-2577 — Build the source scan that finds a peer-bound write of a path, exception text, user name or version (NFR-019, ADR-0207 layer 1)

## Goal

A test in `Surl.Protocol.Abstractions.UnitTests` fails the build whenever production code under `Protocols/` or `Foundation/` can put an exception's text or type, a stack trace, a user name or a version into a byte sent to a peer.

## Context

Layer 1 of ADR-0207, modelled on `Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs`. ADR-0207 (`Documentation/Planning/Decisions/ADR-0207-the-cross-server-check-of-what-a-peer-may-learn.md`), NFR-019 in `Documentation/Product/Requirements.md`, ADR-0006 section 3 and Amendment 9. The scan has no list of servers: it reads every non-test `*.cs` under `Protocols/` and `Foundation/`, so a server added later is scanned the day it exists. A bare `.Message` is not scanned, because surl's own error models have one (about 260 uses); the scan is catch-scoped instead.

## Acceptance criteria

- [x] `PeerDisclosureSourceScanTests` exists in `Foundation/Surl.Protocol.Abstractions.UnitTests` and reads every `*.cs` of every `*.UnitLibrary` under `Protocols/` and `Foundation/` (not `bin`, `obj` or test projects), found by walking from `Surl.slnx`.
- [x] It fails on the uses ADR-0207 lists: inside a `catch (T name)` block or exception filter, `name.Message`, `name.ToString()`, `name.StackTrace`, `name.GetType()`, `name.Source`, `name.InnerException`, and interpolating or concatenating `name`; and anywhere, `Environment.UserName`, `Environment.UserDomainName`, `Environment.MachineName`, `Environment.Version`, `Environment.OSVersion`, `RuntimeInformation.`, `FileVersionInfo`, `AssemblyInformationalVersion`, `GetName().Version` and `GetLastPInvokeErrorMessage`. Tests of the scan feed it a source text holding each and expect the failure to name the file and line.
- [x] The one use Amendment 9 decision 3 permits, MCP `serverInfo.version` in `McpServerIdentity`, is exempt by exact file path and exact symbol, not by scheme, and a second use in any other file fails.
- [x] A use inside a statement that calls a member of an `IExchangeLog`-typed field or parameter declared in the same file is the operator's log and is not flagged; nothing else is exempt.
- [x] Any hit in today's production code is fixed in that library, or filed as its own task and listed in the test's `KnownHits` table with that task ID (checked to name a task on the board).
- [x] `dotnet build -warnaserror` is clean and the project's fast tests pass.

## Notes

Scan: PeerDisclosureSourceScan (lexer that blanks comments and strings, keeps interpolation holes) plus PeerDisclosureSourceScanTests. Found 66 uses in 41 file/rule rows; the .Log property exemption is ADR-0207 Amendment 1. Rows listed in KnownHits against BL-2595..BL-2599.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. PeerDisclosureSourceScanTests (ADR-0207 layer 1) reads every Protocols and Foundation library; today's 41 hit rows are in KnownHits against BL-2595 to BL-2599
