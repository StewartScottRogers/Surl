---
id: BL-2549
title: Union-merge the ADR index in .gitattributes
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [.gitattributes]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2549 — Union-merge the ADR index in .gitattributes

## Goal

Two lanes appending different ADR rows to `Documentation/Planning/Decisions/README.md` no longer conflict on rebase.

## Context

Plan A5 (section 3) and N4 (section 2.1). Evidence (section 1.4): the ADR index had 222 commits in 60 days, the most-edited file; rebase conflicts are resolved inside the integrate lock. Rebase honours merge attributes. Union merge applies only to that append-only file, not to Requirements.md or Glossary.md, whose edits are in place.

## Acceptance criteria

- [x] `.gitattributes` contains `Documentation/Planning/Decisions/README.md merge=union` and no other new merge rule.
- [x] On a throwaway repository or branch pair, two branches each append a different ADR row and a rebase keeps both rows without a conflict; the commands are in Notes.
- [x] Requirements.md and Glossary.md have no union rule.

## Notes

Phase A, no freeze.

Verification commands (throwaway clone): `git checkout -b a`, append row 9991, commit; `git checkout base; git checkout -b b`, append row 9992, commit; `git rebase a` -> no conflict, both rows kept.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. Stewart gave the go on 2026-12-10: Phase A starts after PR #200 merged
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Verified in a throwaway clone (deleted afterwards, never pushed): clone of the branch with the rule, branch a appended row 9991 and branch b (from the same base) appended row 9992 to Decisions/README.md; `git rebase a` on b printed 'Successfully rebased', exit 0, no conflict, and the file held both rows in order. Rule documented with its limits (same-row amendments duplicate the row, order is not sorted, same ADR number twice, header edits) in the README Index section. Requirements.md and Glossary.md have no union rule.
- 2026-12-10: Doing -> Done. Union merge rule added and verified by a rebase of two appended ADR rows
