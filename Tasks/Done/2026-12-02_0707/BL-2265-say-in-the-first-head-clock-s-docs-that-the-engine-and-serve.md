---
id: BL-2265
title: Say in the first head clock's docs that the engine and servers use it
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2246, BL-2247, BL-2248, BL-2249, BL-2250, BL-2251, BL-2252, BL-2253, BL-2254, BL-2255, BL-2256, BL-2231, BL-2232, BL-2233, BL-2234, BL-2235, BL-2236, BL-2237, BL-2238, BL-2239, BL-2240, BL-2241]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary, Documentation/Wiki/Glossary.md]
requirement: NFR-012
created: 2026-11-29
completed: 2026-12-02
---
# BL-2265 — Say in the first head clock's docs that the engine and servers use it

## Goal

The first head clock's XML docs, library `CLAUDE.md` and glossary entry say what the code does once Amendment 6 is built.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). BL-2245 wrote the docs as intent, before any caller existed. The tasks in `depends-on` build the callers (BL-2232, the Gopher selector line, is one), so these statements go false as they land: `Foundation/Surl.Protocol.Abstractions.UnitLibrary/ExchangeContext.cs` ("it does not set it yet", "none calls it yet"), that library's `CLAUDE.md` ("The engine does not set the start and no server calls the method yet"), and the "head timeout" row of `Documentation/Wiki/Glossary.md` ("This is intent").

## Acceptance criteria

- [x] `ExchangeContext.cs`'s XML docs for `FirstHeadClockStartTimestamp` and `GetFirstHeadTimeLeft()` say, from reading the code, that the engine sets the start and which servers time their first head with the method.
- [x] The library's `CLAUDE.md` and the glossary's "head timeout" row say the same, with no statement that the clock is not yet built where it is.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

Listed callers come from grep of GetFirstHeadTimeLeft() call sites; the glossary names no upgrade-timeout status because it was not checked here.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Docs now say the engine sets the start and which servers use the method
