---
id: BL-3142
title: Move audit findings from the Audit tab with a saved GitHub token
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3141]
touches: [.github/board/site/index.html, .github/board/fixtures/findings]
requirement: none
created: 2026-12-30
completed:
---
# BL-3142 — Move audit findings from the Audit tab with a saved GitHub token

## Goal

Stewart can accept, defer, block or reject a finding on the page; the move is committed to the `audit` branch.

## Context

Model: `findingMoves`, the token form, expiry notice and `?contents=` override in Curl's board page (its header
comment describes them). Differences: the key is `surl-board-github-token` (ADR-0243, shared origin with Curl's
page), the token is for the Surl repository only with Contents read and write, and the steps say so. A `?contents=`
override is honoured only on the page's own origin. Test moves against a local stub, never the real repository.

## Acceptance criteria

- [ ] Each status offers exactly the moves `Audit/Findings/README.md` allows, except Stewart's close of an `accepted` finding, which has no button (ADR-0243 decision 7); defer, block and reject require a reason.
- [ ] A move writes `status`, `reason` and one `## Log` line in one commit to `audit`, message `chore(audit): <old> -> <new> <AF-id>`.
- [ ] A 409 reloads the finding and overwrites nothing.
- [ ] Without a token the tab is read-only; "Forget token" removes both stored keys.
- [ ] The token goes only into the `Authorization` header of GitHub API requests; the page source holds no other use of it.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
