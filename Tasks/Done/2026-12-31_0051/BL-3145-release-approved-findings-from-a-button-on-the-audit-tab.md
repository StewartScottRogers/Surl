---
id: BL-3145
title: Release approved findings from a button on the Audit tab
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3142, BL-3144]
touches: [.github/board/site/index.html]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3145 — Release approved findings from a button on the Audit tab

## Goal

The Audit tab releases approved findings as tasks by dispatching `release-approved-findings.yml`.

## Context

Model: the release code (`releaseWorkflow`, `tokenEditSteps`) in Curl's board page. Dispatch with `ref` `master`.
The token then also needs Actions read and write. Test against a local stub with `?contents=`, never the real
repository.

## Acceptance criteria

- [x] With a token, "Release approved findings (N)" counts approved findings whose `task` is `none`, and is hidden when N is 0.
- [x] Each such card has its own release button sending only its ID; the main button sends an empty `findings`.
- [x] After dispatch the page says "Releasing…" and shows "Released as BL-####" once the finding names its task.
- [x] A 403 shows the steps to add the Actions permission; a 404 says the workflow is not on `master` yet.

## Notes

- Releasing is off whenever moving is (no token, refused token, or a query that changes what is shown). A 403 from
  the dispatch does not mark the token refused, as it still moves findings; a 401 does.
- A dispatched finding's button stays off until the page is reloaded, so a failed run is pressed again after a reload.
- Verified in headless Chrome against a localhost stub with a made-up token: 200, 204, 302 (refused), 401, 403, 404
  and 500 answers; nothing was sent to GitHub.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. The Audit tab releases approved findings as tasks by dispatching release-approved-findings.yml; checked against a local stub.
