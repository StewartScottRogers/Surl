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
completed: 2026-12-10
---
# BL-2551 — Decide: Composition stores, Cli help and conformance runners get their own projects

## Goal

An ADR records that Composition stores, Cli help and the conformance runners get their own projects, with their names, seams and reference directions.

## Context

Plan C0 (section 3), sections 2.2 S1, S2, S3. Evidence: simulated capacity 6.94 to 7.77 with Stores, 8.06 with doc and test naming (section 1.2); Composition library has 48 outgoing references and 87 tasks since BL-1900, 78 of which name no protocol project (51 are store work). Decided by Claude under Stewart's delegation. Must cover: names (Surl.Composition.Stores, Surl.Cli.Help, Surl.Conformance.UpstreamTestCases, Surl.Conformance.CurlPort, each with .UnitLibrary and .UnitTests); the seams; reference directions; Stores as a composition root (added to `CompositionRoots` in ProtocolIsolationTests.cs line 60); CommandLineStoreSeeds staying in Composition so Stores does not reference Cli; CommandLineOutcome carrying requests (prerequisite C7). Amends ADR-0099 decision 11 and ADR-0124 decision 2's composer wording. ADR-0079 unchanged (no new category) and ADR-0002's table unchanged. Rejected alternatives (section 2.2) are recorded. The ADR records the SHA the refactor branches from, and the start conditions in plan section 5. Depends on M1 (BL-2550), which may change or drop the splits, and A4 (BL-2548, `next-adr`).

## Acceptance criteria

- [x] The ADR exists under `Documentation/Planning/Decisions/` with a row in the README index, marked "Decided by Claude under Stewart's delegation".
- [x] It states the four project pairs, their folders, seams and reference directions, and that Stores is a composition root.
- [x] It states that ADR-0099 decision 11 and ADR-0124 decision 2 are amended, and that ADR-0079 and ADR-0002 are not.
- [x] It records the rejected options of plan section 2.2 and the M1 outcome.
- [x] It records the master SHA the refactor branches from, with CI green on three OSes at that commit, and that `git worktree list` shows only the main checkout (plan section 5, conditions 1-6).

## Notes

Not a freeze task. Leaves plan section 5's start conditions to be verified before BL-2552 starts. If M1 dropped or changed the splits, rewrite this task first.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
- 2026-12-10 13:27 local: Lane started. Wrote ADR-0206 (index row, plan section 5b). Every type, file and project it cites was grepped on factory/phase-1 at 380ff5763. Found beyond the plan: Cli use in MailStoreRegistration and AccountGroupExpansion, AdditionalStore -> ComposedProtocolServices, MailOwnerAgreement, IdentifierRandomNumberGenerator, MailboxComposition, Surl.Control reference, Surl.Control.UnitTests using AiHelpText, and the S3 file list (ADR-0206 decision 8).
- 2026-12-10: Last criterion NOT met, so the task stays in Doing for the coordinator. State at 13:27: master is 72a9a972c; its ci.yml run has the Windows, Linux and macOS build-and-test jobs green but is marked failed (macOS "Upstream test cases" cancelled), so no all-green master SHA exists to record. `git worktree list` shows two locked lane worktrees besides the main checkout. Baseline Measure-CodeQuality report and the byte oracle (conditions 4 and 5) not made. Once a ci.yml run on master is green in every job, append the SHA to ADR-0206's Log and tick this box.
- 2026-12-10: Coordinator: recorded in ADR-0206's Log: master 4166e1e34 (merge of 380ff5763, CI green on three OSes: ci.yml 48639820766, release.yml 48639820681); worktree list shows only the main checkout. Conditions 4 and 5 (baseline coverage report, byte oracle) are BL-2552's first steps.
- 2026-12-10: Doing -> Done. ADR-0206 decided; master 4166e1e34 recorded with CI green on three OSes
