---
id: BL-3142
title: Move audit findings from the Audit tab with a saved GitHub token
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3141]
touches: [.github/board/site/index.html, .github/board/fixtures/findings, Audit/Findings/README.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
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

- [x] Each status offers exactly the moves `Audit/Findings/README.md` allows, except Stewart's close of an `accepted` finding, which has no button (ADR-0243 decision 7); defer, block and reject require a reason.
- [x] A move writes `status`, `reason` and one `## Log` line in one commit to `audit`, message `chore(audit): <old> -> <new> <AF-id>`.
- [x] A 409 reloads the finding and overwrites nothing.
- [x] Without a token the tab is read-only; "Forget token" removes both stored keys.
- [x] The token goes only into the `Authorization` header of GitHub API requests; the page source holds no other use of it.

## Notes

- Moves write to `StewartScottRogers/Surl`, branch `audit`, whatever `?repo` and `?auditBranch` say; they are off when the query changes which findings are shown, unless the preview `?contents=` is in effect.
- A token not made of letters, digits and underscores is not saved: a browser quotes an unusable header value in its error message.
- Verified in headless Chrome against a local stub with a made-up token; the fixtures needed no change.
- `Audit/README.md` does not mention the tab, so only `Audit/Findings/README.md` changed.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Stewart can move audit findings from the Audit tab with a saved token; each move is one commit to the audit branch.
