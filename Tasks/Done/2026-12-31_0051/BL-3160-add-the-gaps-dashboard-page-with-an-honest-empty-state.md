---
id: BL-3160
title: Add the Gaps dashboard page with an honest empty state
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3159]
touches: [.github/gaps/site/index.html, .github/gaps/fixtures]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3160 — Add the Gaps dashboard page with an honest empty state

## Goal

`.github/gaps/site/index.html` draws Surl's gap data from the `data.json` beside it, and says so when there is none.

## Context

Copy and trim the Curl port's `.github/gaps/site/index.html` (branch `work/dark-factory`, read with `gh api`).
The fields are those of ADR-0243's `data.json` schema 1. Keep it one self-contained file (no external script, font
or stylesheet) and keep Curl's rule that `?data=` is honoured only on the page's own origin. Preview:
`dotnet run --file .github/gource/serve.cs -- .github/gaps 8000`, then
`http://localhost:8000/site/index.html?data=../fixtures/data.json`; check the drawn page with
`msedge --headless --dump-dom <url>`. Fixture numbers are made up and are labelled as such inside the fixture.

## Acceptance criteria

- [x] With no `data.json` (404) the page shows "No gap analysis has been published yet." and no score, chart or zero.
- [x] With `.github/gaps/fixtures/data.json` it shows the lowest platform's score as headline and each area per platform with match, gap, unmeasured and excluded counts.
- [x] With an empty `history` it shows no trend chart, and with an empty `open` it says "No gap findings have been recorded yet.", not "No gaps".
- [x] A link to `../coverage/` is labelled as Surl's own quality gates, not a comparison with curl.
- [x] A `schema` other than 1 shows a message saying the page cannot read it.

## Notes

- The page and three fixtures (`data.json`, `empty.json`, `unknown-schema.json`) are written. The drawn page was
  checked with `msedge --headless --dump-dom` and a screenshot (server on port 8731) with no `data.json`, with each
  fixture and with an off-origin `?data=`.
- With `lowest: null` the headline says nothing has been measured yet, with no score.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. the gap dashboard page draws data.json schema 1 and says honestly when none is published
