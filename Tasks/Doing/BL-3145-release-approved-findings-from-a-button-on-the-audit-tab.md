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
completed:
---
# BL-3145 — Release approved findings from a button on the Audit tab

## Goal

The Audit tab releases approved findings as tasks by dispatching `release-approved-findings.yml`.

## Context

Model: the release code (`releaseWorkflow`, `tokenEditSteps`) in Curl's board page. Dispatch with `ref` `master`.
The token then also needs Actions read and write. Test against a local stub with `?contents=`, never the real
repository.

## Acceptance criteria

- [ ] With a token, "Release approved findings (N)" counts approved findings whose `task` is `none`, and is hidden when N is 0.
- [ ] Each such card has its own release button sending only its ID; the main button sends an empty `findings`.
- [ ] After dispatch the page says "Releasing…" and shows "Released as BL-####" once the finding names its task.
- [ ] A 403 shows the steps to add the Actions permission; a 404 says the workflow is not on `master` yet.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
