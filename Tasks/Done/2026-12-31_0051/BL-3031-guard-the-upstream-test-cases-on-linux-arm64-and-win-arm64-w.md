---
id: BL-3031
title: Guard the upstream test cases on linux-arm64 and win-arm64 with passing lists
priority: Low
assignee: Claude
pipeline: direct
depends-on: [BL-3028]
touches: [Documentation/Conformance, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Documentation/Product, Documentation/Planning/Decisions, README.md]
requirement: none
created: 2026-12-26
completed: 2026-12-26
---
# BL-3031 — Guard the upstream test cases on linux-arm64 and win-arm64 with passing lists

## Goal

A release's conformance jobs for `linux-arm64` and `win-arm64` fail when an upstream case that passed on that platform stops passing.

## Context

Found by BL-3028, which did this for `osx-x64`: these two platforms run the same conformance job and have no passing list, so a regression there fails nothing. Their release runs upload `upstream-test-case-results-<rid>`. Follow BL-3028's commit for everything that lists the platforms.

## Acceptance criteria

- [x] Both passing lists are committed unchanged from a CI run named in the Notes, after two runs with the same results.
- [x] A dry run of `release.yml` passes with the lists, and the pass-rate table states both platforms' rates.

## Notes

- 2026-12-26: Lists copied unchanged from the artifacts `upstream-test-case-results-linux-arm64` and `-win-arm64` of CI
  run 52032447083 (release `v0.4.0-preview.36`, `e8c3fc95`). Run 52025704593 (dry run of `5a2ee652`) wrote files with
  identical SHA-256 on both platforms (results and passing list), so no case differs.
  - `linux-arm64`: list 1338 lines, `83F23DA14BA0...`; results 1338 pass, 0 fail, 675 skip.
  - `win-arm64`: list 1225 lines, `20FDF3D7E50B...`; results 1225 pass, 0 fail, 788 skip.
- No rows added to published releases.
- What to check in the next factory merge pull request's release dry run, before ticking the second box, for
  `linux-arm64` and `win-arm64`:
  1. `Conformance against the published <rid>` is green.
  2. Its `upstream-test-cases` step log has no `No passing list at` line.
  3. Its artifact's results file has 1338 / 1225 `pass`, 0 `fail`, 675 / 788 `skip`.
  4. The `pass-rate` job's summary shows both rows at 100.0%.
- 2026-12-26: Run 52041792105, the `Release` dry run of pull request 270 (`50bcaa9d6`), passed whole and passed all four checks on both platforms: jobs green, no `No passing list at` line, results 1338 pass, 0 fail, 675 skip (`linux-arm64`) and 1225 pass, 0 fail, 788 skip (`win-arm64`), and both rows at 100.0% in the summary.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Blocked. Waiting for the next factory merge pull request's release dry run
- 2026-12-26: Blocked -> Doing.
- 2026-12-26: Doing -> Done. A release now fails when a listed upstream case stops passing on linux-arm64 or win-arm64
