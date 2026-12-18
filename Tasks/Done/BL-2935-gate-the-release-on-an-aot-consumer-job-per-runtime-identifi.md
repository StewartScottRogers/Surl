---
id: BL-2935
title: Gate the release on an AOT consumer job per runtime identifier and on every symbol check
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2930, BL-2933, BL-2934]
touches: [.github/workflows/release.yml]
requirement: NFR-021
created: 2026-12-17
completed: 2026-12-17
---
# BL-2935 — Gate the release on an AOT consumer job per runtime identifier and on every symbol check

## Goal

`release.yml` has an `aot-consumer` job that runs `Test-AotConsumer.ps1` on a runner of each of the six runtime identifiers against the package the `pack` job built, and the `release` job cannot start unless it and every symbol and Source Link check passed.

## Context

ADR-0229 decisions 3 and 5; requirement items 6 and 8. Edit `.github/workflows/release.yml` only. New job `aot-consumer`, `needs: pack`, with the same six-entry `matrix.include` as `publish` (`rid` and `runner` per entry), `fail-fast: false`, `timeout-minutes: 45`; steps: `actions/checkout@v4`, `actions/setup-dotnet@v4` with `global.json`, vswhere on PATH and the Linux toolchain steps copied from `publish`, `actions/download-artifact@v4` for `nuget-packages` into `nupkg`, then `pwsh ./Test-AotConsumer.ps1 -PackageDirectory nupkg -Version $VERSION -RuntimeIdentifier ${{ matrix.rid }}` with the `VERSION` step copied from `publish`. If BL-2933 found a debugger on a runner, add a step installing it from the image's package manager and pass `-RequireDebugger` on the legs where it is available; otherwise leave it off. Add `aot-consumer` to the `release` job's `needs` list (today `[publish, fast-tests, conformance, pass-rate, pack]`), so a failed leg blocks both the GitHub release and the nuget.org push; update the header comment (what proves each package) to say so. Dry run as in BL-2930.

## Acceptance criteria

- [x] A release.yml dry run shows six `aot-consumer` legs; each passes, with the run id and conclusions in the Log.
- [x] The `release` job's `needs` includes `aot-consumer`, `publish` (which now holds the native symbol checks) and `pack` (which holds the Source Link and symbol-package checks): print the line with `Select-String` in the Log.
- [x] A deliberately failing leg (a local reproduction by passing a package of the wrong version to the script, exit code in the Log) fails its job, and the Log explains why `release` is then skipped (a failed `needs` job skips the dependent job).
- [x] The header comment of release.yml lists the AOT consumer proof among the checks in the "What proves each package" list.
- [x] The workflow still parses: `gh workflow view release.yml` or `actionlint`-equivalent reading of the file by the dry run succeeds.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Doing -> Blocked. Waiting for run:50214553136 (release dry run on factory/bl2935-release-dry-run; 4 of 6 aot-consumer legs passed, osx-x64 and osx-arm64 queued for the macOS runner pool)
- 2026-12-17: Coordinator: release dry run 50214553136 on `factory/bl2935-release-dry-run`: AOT consumer win-x64, win-arm64, linux-x64, linux-arm64, osx-x64 and osx-arm64 all success (the macOS legs after about 35 minutes queued). The workflow parsed and ran. `Select-String` on release.yml line 683: `needs: [publish, fast-tests, conformance, pass-rate, pack, aot-consumer]`; the header (lines 36-39) lists the AOT consumer proof. Failing leg: the lane's local run with a package directory lacking `Surly.Surl.Api.9.9.9-wrong.nupkg` printed `FAIL Step 1 (package present) failed` and exited 1; a failed job in `needs` skips `release`, so neither the GitHub release nor the nuget.org push runs.
- 2026-12-17: Blocked -> Doing. run:50214553136 completed: all six aot-consumer legs passed
- 2026-12-17: Doing -> Done. Release gated on six AOT consumer legs; dry run 50214553136 green
