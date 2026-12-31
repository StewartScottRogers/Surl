---
id: BL-3041
title: Cover the intermediate store's removal on a runner that denies it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests]
requirement: NFR-002
created: 2026-12-26
completed: 2026-12-26
---
# BL-3041 — Cover the intermediate store's removal on a runner that denies it

## Goal

`CurrentUserIntermediateStore.Remove` is within the gates on a hosted Windows runner as well as on a developer's computer.

## Context

Coverage gate run 52044065468 (BL-3035) left line 46 of `Foundation/Surl.Networking.UnitLibrary/UserIntermediateStores.cs` (`store.Remove(held)` in `CurrentUserIntermediateStore.Remove`) uncovered on `windows-latest` (line 85.71%); the same commit's library measures 100% on Windows here. Only `Dispose_AChainWithAFreshIntermediate_HoldsItWhileServingAndNeverThrows` reaches it, through the real current-user store, and a hosted runner denies that removal (BL-2802). ADR-0233: the gate is not loosened for it; the code or its tests change.

## Acceptance criteria

- [x] The removal of each held certificate is covered by a fast test that does not need the machine to allow a removal from the real store, with no coverage exclusion added and no threshold changed.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Networking.UnitLibrary` reports no failing member here, and a Coverage gate run names none for that library (the run is named in the Notes).

## Notes

- Seam: `UserIntermediateStores.RemoveEach(held, remove)`, the loop that was in `CurrentUserIntermediateStore.Remove`; `Remove` passes it the same `Find` result and `store.Remove`. A new fast test calls it with a recording removal, opening no store and using the shared certificates. Behaviour is unchanged: same entries, same order, same exceptions.
- Inferred from run 52044065468, not proved: only line 46 was uncovered, so `Find` likely returned nothing on the runner rather than the removal throwing.
- Here: `Measure-CodeQuality.ps1 -Library Surl.Networking.UnitLibrary` reports 0 failing members. Whole fast suite: 107 test projects, 40956 passed, 12 skipped, 0 failed.
- Coverage gate run 52051112856 is on branch `factory/bl-3041-work` (commit 7a22911a7: the change a55940f91 plus a temporary `push` trigger that never lands). The change lands before the run ends; box 2 waits for the run: no gap may name `Surl.Networking`. Deleting the branch needs Stewart.
- 2026-12-26: Run 52051112856 passed: all four shards and the gate are green, so no library has a gap there, `Surl.Networking` included. Slowest shard 16 minutes. It did not hold BL-3040's change, so its Ws lines were covered by luck of timing in that run.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Blocked. Waiting for run:52051112856 (Coverage gate)
- 2026-12-26: Blocked -> Doing.
- 2026-12-26: Doing -> Done. The Coverage gate run 52051112856 names no gap
