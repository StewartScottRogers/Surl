---
id: BL-3159
title: Decide how Surl's audit and gap offices work and what their board tabs show
priority: High
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0243-surls-audit-and-gap-offices.md, Documentation/Planning/Decisions/README.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3159 — Decide how Surl's audit and gap offices work and what their board tabs show

## Goal

ADR-0243 records the design the audit and gap tasks build to, so none of them has to decide anything.

## Context

Stewart asked on 2026-12-30: "Make sure the Surl task board has an Audit tab and a Gaps tab like those on Curl".
Study the Curl port read-only: `gh api "repos/StewartScottRogers/Curl/contents/<path>?ref=work/dark-factory" -H "Accept: application/vnd.github.raw"`
for `.github/board/site/index.html`, `.github/gaps/site/index.html`, `.github/workflows/gource.yml`,
`release-approved-findings.yml`, `Audit/README.md`, `Audit/Triage.md`, `Gap/README.md`. Its code may be copied;
its findings and scores are never evidence (ADR-0003). Surl has no dark factory shifts: lanes are subagents and the
coordinator is an interactive session (root `CLAUDE.md`, "Dark factory").

Proposed answers, to adopt unless the code shows one is wrong:
- Findings and audit scorecards live only on an `audit` branch (`Audit/Findings`, `Audit/Scorecards`); tools,
  instructions and agents live on `factory/phase-1`. The `audit` branch is never merged, so no new exception to the
  git rules is needed. Gap files all live on `factory/phase-1`; there is no `gap` branch.
- Finding statuses `proposed`, `accepted`, `deferred`, `blocked`, `rejected`, `closed`, with Curl's allowed moves.
  Only Stewart accepts or rejects. No standing accept is carried over from Curl.
- Offices are run by an interactive session starting subagents (no herdr, no `claude -p` script). Lanes start none.
- No change to `.claude/settings.json` or the hooks. State plainly what this leaves unguarded.
- Gap areas first: `behaviour` (upstream test cases, from `Upstream-Test-Case-Pass-Rate.md`) and `protocols`
  (URL schemes of the builds pinned in `UpstreamCurlBuilds.json` against what surl serves). Each item is `match`,
  `gap`, `unmeasured` or `excluded`; score is match of match+gap+unmeasured; headline is the lowest platform.
- `data.json` schema 1: `generated`, `release`, `lowest`, `areas` (per platform the four counts), `history`, `open`.
- Both board pages are on the origin `stewartscottrogers.github.io`, so they share `localStorage`: Surl's token key
  is `surl-board-github-token`, never Curl's.

## Acceptance criteria

- [x] ADR-0243 is marked "Decided by Claude under Stewart's delegation" and states where each office's files live and on which branch.
- [x] It states the finding statuses, the allowed moves and who may make each.
- [x] It states what the gap areas measure, the scoring rule and the `data.json` schema field by field.
- [x] It states who runs each office, how independence from lanes is kept and what is not guarded.
- [x] `Documentation/Planning/Decisions/README.md` has its index row and the fast tests that check the index pass.

## Notes

- 2026-12-30: ADR-0243 written. The proposed answers were adopted; added: a push to `audit` must start no workflow (a follow-up task, which BL-3163 waits for), and the page offers no button for Stewart's close of an accepted finding, as Curl's offers none.
- Curl was read from the local clone (`origin/work/dark-factory` at 5fd42a007a) because the GitHub API was rate limited.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. ADR-0243 records the design of the audit and gap offices and their board tabs
