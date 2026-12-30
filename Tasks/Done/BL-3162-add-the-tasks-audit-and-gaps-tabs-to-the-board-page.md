---
id: BL-3162
title: Add the Tasks, Audit and Gaps tabs to the board page
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3161]
touches: [.github/board/site/index.html]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3162 — Add the Tasks, Audit and Gaps tabs to the board page

## Goal

The board page has Tasks, Audit and Gaps tabs; Audit says no audit has run and Gaps shows the dashboard.

## Context

Model: `nav.tabs`, `panel-tasks`, `panel-audit`, `panel-gaps` and the gaps iframe in Curl's
`.github/board/site/index.html` (`work/dark-factory`). Preview:
`dotnet run --file .github/gource/serve.cs -- .github/board 8000`, fixtures through `?tree=` and `?status=` as the
page's header comment says; check with `msedge --headless --dump-dom`. Reading findings is BL-3141's work.

## Acceptance criteria

- [x] `#tasks` (and no hash) shows the charts, lanes and kanban as before; `#audit` and `#gaps` show only their own panel, with `aria-selected` on the chosen tab.
- [x] The Audit panel says "The audit office has raised no findings yet: it is still being set up." with no columns or counts.
- [x] The Gaps panel loads `../gaps/` in a frame only when first opened and links to it full page.
- [x] The header comment describes the three tabs.

## Notes

As the Curl page does, the header links Gource, Coverage and Gaps, and the framed dashboard's own site links are
hidden. Checked in headless Edge against a scratch copy of the published layout (`board/` beside `gaps/`): every
starting hash and tab switches from `#audit`, with both charts drawing when the page first loaded on `#audit`. The
documented local preview serves `.github/board` alone, so the Gaps frame finds no `../gaps/` there.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. The board page has Tasks, Audit and Gaps tabs; Audit says no findings yet and Gaps frames the dashboard.
