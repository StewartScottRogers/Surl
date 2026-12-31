---
id: BL-3161
title: Publish the Gaps dashboard page from gource.yml and carry it over on every render
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3160]
touches: [.github/workflows/gource.yml]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3161 — Publish the Gaps dashboard page from gource.yml and carry it over on every render

## Goal

The page is served at `https://stewartscottrogers.github.io/Surl/gaps/` and no render removes it.

## Context

Model: the `gaps-page` job and the `gaps/` lines of the `render` job in Curl's `gource.yml` (`work/dark-factory`).
In Surl's file, `board-page` runs only on `factory/phase-1`; the render force-pushes a single-commit `gource` branch
and must carry `gaps/` over as it does `board/`: `gaps/index.html` from the checkout when it has one, otherwise from
the `gource` branch; `gaps/data.json` always from the branch. Scheduled renders run `master`'s copy of the workflow,
so the carry-over holds for them only once this is merged to `master` by the coordinator's usual merge.

## Acceptance criteria

- [x] A `gaps-page` job runs only on `refs/heads/factory/phase-1`, in concurrency group `gource-gaps`, not gated on `decide`.
- [x] It commits `gaps/index.html` to `gource` without force, only when changed, retries a refused push, and asks for a Pages build.
- [x] The `render` job carries `gaps/index.html` and `gaps/data.json` over and adds `gaps` to its commit when present; a missing file does not fail the job.
- [x] The workflow's header comment and the generated branch `README.md` text name the job and `gaps/`.
- [x] The YAML parses and the Notes hold the `gh run view` URL of a run on `factory/phase-1` where `gaps-page` succeeded, or say it was not yet observed and why.

## Notes

- `gaps-page` follows Curl's job and Surl's `board-page`: it starts `gource` as an orphan branch when there is none. It
  publishes the page only; `gaps/data.json` is carried over by `render` and written by nothing yet.
- Checked locally: `bash -n` on the run blocks, and the `gaps-page` script run twice against a throwaway bare
  repository (publishes once, then finds nothing to publish). No YAML parser is installed here, so the parse is
  shown by GitHub accepting the run.
- Run: `gh run view 52848180603`, https://github.com/StewartScottRogers/Surl/actions/runs/52848180603 (commit 5bbd8aebd on
  `factory/phase-1`): `gaps-page` succeeded. https://stewartscottrogers.github.io/Surl/gaps/ answered HTTP 200 on
  2026-12-30. `render` was skipped in that run, so the carry-over has not yet been seen on a runner.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. gource.yml publishes the Gaps dashboard to gaps/ on the gource branch and every render carries it over
