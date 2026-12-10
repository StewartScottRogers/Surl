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
completed:
---
# BL-2549 — Union-merge the ADR index in .gitattributes

## Goal

Two lanes appending different ADR rows to `Documentation/Planning/Decisions/README.md` no longer conflict on rebase.

## Context

Plan A5 (section 3) and N4 (section 2.1). Evidence (section 1.4): the ADR index had 222 commits in 60 days, the most-edited file; rebase conflicts are resolved inside the integrate lock. Rebase honours merge attributes. Union merge applies only to that append-only file, not to Requirements.md or Glossary.md, whose edits are in place.

## Acceptance criteria

- [ ] `.gitattributes` contains `Documentation/Planning/Decisions/README.md merge=union` and no other new merge rule.
- [ ] On a throwaway repository or branch pair, two branches each append a different ADR row and a rebase keeps both rows without a conflict; the commands are in Notes.
- [ ] Requirements.md and Glossary.md have no union rule.

## Notes

Phase A, no freeze.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. Stewart gave the go on 2026-12-10: Phase A starts after PR #200 merged
- 2026-12-10: Backlog -> Doing.
