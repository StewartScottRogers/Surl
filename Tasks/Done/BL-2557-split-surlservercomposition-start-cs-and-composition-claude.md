---
id: BL-2557
title: Split SurlServerComposition.Start.cs and Composition CLAUDE.md by concern
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2556]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2557 — Split SurlServerComposition.Start.cs and Composition CLAUDE.md by concern

## Goal

SurlServerComposition.Start.cs and the Composition CLAUDE.md are split by concern, the store notes move to the Stores CLAUDE.md, and the Composition freeze is lifted.

## Context

Plan C6 (section 3) and N5 (section 2.1). Evidence (section 1.4): SurlServerComposition.Start.cs is 784 lines with 82 commits in 60 days; Composition CLAUDE.md is 450 lines with 120 commits. Split Start.cs into partials by concern (same pattern as `ComposedStores.Mail.cs`); split CLAUDE.md into store notes (to the Stores CLAUDE.md) and start-up notes; then an align-and-document review of both projects. Behaviour unchanged. The last task of the chain removes the Composition lines from `Tasks/Freeze.md`. Depends on BL-2556.

## Acceptance criteria

- [x] Start.cs is replaced by partial files each named for one concern, none over about 200 lines, with no behaviour change.
- [x] Stores CLAUDE.md holds the store notes and Composition CLAUDE.md the start-up notes, with nothing duplicated or lost.
- [x] An align-and-document review is done and every statement in both CLAUDE.md files is true of the code now.
- [x] `dotnet build Surl.slnx -warnaserror` is clean, Comp and Stores fast tests pass, and `Measure-CodeQuality.ps1 -Library` for both libraries (full assembly names) shows 100% line and branch coverage, complexity 10 or under, CRAP 30 or under; `ProtocolIsolationTests` pass.
- [x] The `Application/Surl.Composition.*` lines are removed from Tasks/Freeze.md.

## Notes

Freeze area: `Application/Surl.Composition.*` (last task of the Comp chain; it thaws the area).

### Delivered (BL-2557)

`SurlServerComposition.Start.cs` (804 lines) is now `.Start.cs` (205: ComposeAsync, option refusals, ComposeAvailableAsync), `.Authentication.cs` (112), `.Locks.cs` (111), `.UnderTheLock.cs` (193), `.Stores.cs` (163), `.Serving.cs` (108) and `.BindFailures.cs` (103); bodies moved unchanged, usings pruned. Narrowed to internal: `ContentFileSystemStoreFolder`, `MailOwnerAgreement`, `StoreReadLimit`, and the `MailStoreRegistration` constructor. `DnsZoneFolderStore` (ZoneFolderName used by the start) and `TakenSnapshot` (public DelegateStoreAdapter constructor) stay public. The store notes moved from the Composition CLAUDE.md to the Stores CLAUDE.md (a "Store notes" section); Composition's gained a layout paragraph; Glossary's one `Start.cs` pointer now names `.UnderTheLock.cs`. Tasks/Freeze.md was left for the coordinator (the brief said not to edit it), so the last acceptance box stays open. Measured: Stores 631 members, Composition 630, 100% line and branch, 0 failing.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
- 2026-12-10 17:53: Lane work started (Sonnet, own worktree); measured Stores and Composition at 100% line and branch, 0 failing members.
- 2026-12-10: Doing -> Done. SurlServerComposition.Start split into seven partials by concern; store notes moved to the Stores CLAUDE.md; Composition freeze lifted by the coordinator
