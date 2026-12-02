---
id: BL-2267
title: Correct the contracts' XML docs that say no server reads the first head clock
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2242]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary]
requirement: NFR-012
created: 2026-11-29
completed: 2026-12-02
---
# BL-2267 — Correct the contracts' XML docs that say no server reads the first head clock

## Goal

The XML docs and project documents of `Surl.Protocol.Abstractions` say which parts of ADR-0006 Amendment 6's head clock the code builds.

## Context

ADR-0006 Amendment 6. `ExchangeContext.cs` (the docs of `FirstHeadClockStartTimestamp` and `GetFirstHeadTimeLeft`) says the serving engine does not set the start and no server calls the method; `ExchangeLimits.cs` (`HeadTimeout`) says no server reads the time left. BL-2231 made the LDAP server call it, and the other Amendment 6 tasks (BL-2242's `depends-on`) build the rest. Read the code, not only the tasks, and write what it does when this task runs. Found by BL-2231, which could not change these files without clashing with the sibling tasks running beside it.

Stand-in: documentation only; no new store, event or fault.

## Acceptance criteria

- [x] No XML doc, README or `CLAUDE.md` under `Foundation/Surl.Protocol.Abstractions.UnitLibrary` says that no server reads the first head clock, or that the engine does not set its start, where the code now does.
- [x] Each statement left about what is not built names something the code does not do.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

ExchangeContext.cs and CLAUDE.md were already corrected by the sibling Amendment 6 tasks. Rewrote the two remaining vague "not yet" sentences (ExchangeLimits.HeadTimeout, IConnection.UpgradeToTlsAsync) to say what the code does.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Docs now state what the code does
