---
id: BL-2551
title: Decide: Composition stores, Cli help and conformance runners get their own projects
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2548, BL-2550]
touches: [Documentation/Planning/Decisions/README.md, Documentation/Planning/Project-Split-Plan.md]
requirement: none
created: 2026-12-10
completed:
---
# BL-2551 — Decide: Composition stores, Cli help and conformance runners get their own projects

## Goal

An ADR records that Composition stores, Cli help and the conformance runners get their own projects, with their names, seams and reference directions.

## Context

Plan C0 (section 3), sections 2.2 S1, S2, S3. Evidence: simulated capacity 6.94 to 7.77 with Stores, 8.06 with doc and test naming (section 1.2); Composition library has 48 outgoing references and 87 tasks since BL-1900, 78 of which name no protocol project (51 are store work). Decided by Claude under Stewart's delegation. Must cover: names (Surl.Composition.Stores, Surl.Cli.Help, Surl.Conformance.UpstreamTestCases, Surl.Conformance.CurlPort, each with .UnitLibrary and .UnitTests); the seams; reference directions; Stores as a composition root (added to `CompositionRoots` in ProtocolIsolationTests.cs line 60); CommandLineStoreSeeds staying in Composition so Stores does not reference Cli; CommandLineOutcome carrying requests (prerequisite C7). Amends ADR-0099 decision 11 and ADR-0124 decision 2's composer wording. ADR-0079 unchanged (no new category) and ADR-0002's table unchanged. Rejected alternatives (section 2.2) are recorded. The ADR records the SHA the refactor branches from, and the start conditions in plan section 5. Depends on M1 (BL-2550), which may change or drop the splits, and A4 (BL-2548, `next-adr`).

## Acceptance criteria

- [ ] The ADR exists under `Documentation/Planning/Decisions/` with a row in the README index, marked "Decided by Claude under Stewart's delegation".
- [ ] It states the four project pairs, their folders, seams and reference directions, and that Stores is a composition root.
- [ ] It states that ADR-0099 decision 11 and ADR-0124 decision 2 are amended, and that ADR-0079 and ADR-0002 are not.
- [ ] It records the rejected options of plan section 2.2 and the M1 outcome.
- [ ] It records the master SHA the refactor branches from, with CI green on three OSes at that commit, and that `git worktree list` shows only the main checkout (plan section 5, conditions 1-6).

## Notes

Not a freeze task. Leaves plan section 5's start conditions to be verified before BL-2552 starts. If M1 dropped or changed the splits, rewrite this task first.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
