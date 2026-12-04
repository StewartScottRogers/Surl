---
id: BL-2368
title: Record libtest case 1533 passing on linux-x64 from CI run 47381510421
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2368 — Record libtest case 1533 passing on linux-x64 from CI run 47381510421

## Goal

The linux-x64 passing list and pass-rate row show upstream libtest case 1533 passing, as CI run 47381510421 measured it.

## Context

BL-2362 (commit 48cba9ef0) fixed the stall that made case 1533 time out on linux-x64: a 401-answered upload's unread body arrived glued to the next head's method (`aaaPOST`). CI run 47381510421 (https://github.com/StewartScottRogers/Surl/actions/runs/47381510421, commit 48cba9ef0) recorded `test1533 pass` in `upstream-test-case-results.linux-x64.txt`, and its `upstream-test-cases-passing.linux-x64.txt` artifact lists 1533 (`gh run download 47381510421`). Update the files the way BL-2359 and BL-2362 did (see their task files in Tasks/Done).

## Acceptance criteria

- [x] `upstream-test-cases-passing.linux-x64.txt` lists 1533, and no case was removed from it.
- [x] The linux-x64 row of `Upstream-Test-Case-Pass-Rate.md` shows run 47381510421's commit and counts, with one sentence saying 1533 now passes because of BL-2362.
- [x] The whole-solution build is clean and the fast tests are green.

## Notes

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-04: Doing -> Done. Case 1533 recorded passing on linux-x64 from CI run 47381510421 (1,505 of 1,505)
