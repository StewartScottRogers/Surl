---
id: BL-2546
title: Integrate with a short lock: verify outside, confirm inside
priority: High
assignee: Claude
pipeline: docs
depends-on: [BL-2545]
touches: [Documentation/Planning/Decisions/README.md, CLAUDE.md, .claude/commands/task-run.md, .claude/skills/verify]
requirement: none
created: 2026-12-10
completed:
---
# BL-2546 — Integrate with a short lock: verify outside, confirm inside

## Goal

Integration into `factory/phase-1` becomes "verify outside the lock, confirm inside": the lock is held about 0.5-2.5 minutes instead of 4-5, and an ADR records the change.

## Context

Plan A2 (section 3) and recommendation N1 (section 2.1). Evidence (section 1.1): median claim-to-done 17 min, merged-task gaps median 4.4 min, ceiling about 15 landings an hour because the lock covers fetch, rebase, dedupe, whole-solution build and whole fast suite. Procedure from N1: outside the lock fetch, rebase, full `dotnet build -warnaserror`, fast tests, record the verified base SHA. Under the lock fetch again; if origin has not moved then dedupe, move the task and push. If it moved, rebase (on a conflict release the lock, resolve outside, start again), run an incremental whole-solution `dotnet build Surl.slnx -warnaserror`, then `dotnet test` only the affected projects from `Get-AffectedProjects.ps1` (BL-2545); full suite when a solution-wide file or Surl.Protocol.Abstractions changed. Safety nets stay: CI on three OSes before every master merge, and the coordinator runs the whole fast suite at least every 10 integrations and before each frozen merge pull request. ADR number from `next-adr` (BL-2548) if it is Done, else the next free number. Amends the integration step of ADR-0029 and ADR-0047. Keep the mkdir acquire snippet (memory: a poll loop once locked itself out). Also see plan section 6 follow-up 2 (log lock hold times).

## Acceptance criteria

- [ ] A new ADR, marked "Decided by Claude under Stewart's delegation", amends the integration step of ADR-0029 and ADR-0047 and has a row in `Documentation/Planning/Decisions/README.md`.
- [ ] Root `CLAUDE.md` "Dark factory - Integration" and `.claude/commands/task-run.md` describe the verify-outside, confirm-inside steps, the release of the lock on a rebase conflict, and the mkdir acquire snippet.
- [ ] The verify skill and the coordinator's subagent brief text name the affected-projects step and the full-suite fallback.
- [ ] Both paths (origin unmoved, origin moved) are dry-run on a throwaway branch and the result is written in Notes.
- [ ] The documents say the coordinator times the first 10 integrations after this lands.

## Notes

Phase A, no freeze. Prose and process documents only; no C# changes.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. Stewart gave the go on 2026-12-10: Phase A starts after PR #200 merged
- 2026-12-10: Backlog -> Doing.
