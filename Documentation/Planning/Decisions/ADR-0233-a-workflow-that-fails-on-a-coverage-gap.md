# ADR-0233 - A workflow that fails on a coverage gap

- **Status:** Accepted
- **Date:** 2026-12-26
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions")
- **Task:** BL-3035 (NFR-002, NFR-003, NFR-005)

## Context

`Measure-CodeQuality.ps1` exits 1 when a member is outside the line coverage, branch coverage,
complexity or CRAP gates, but nothing acted on it: `gource.yml` publishes the report and ignores
the exit code. A gap could reach `master` unnoticed.

## Decision

1. A workflow of its own, `.github/workflows/coverage-gate.yml`, runs the script on Windows for a
   pull request to `master` and by hand, and fails when the script does. It does not run on every
   push: a lane's partial work is not expected to be at the gates, and the run is not cheap.
2. It splits the production libraries, in path order, into four shards, each running
   `Measure-CodeQuality.ps1 -Library`. The list comes from the `.csproj` files tracked in the
   checkout, so a new library is picked up without an edit.
3. A final job fails unless every library in the checkout appears exactly once in the shards'
   JSON and every shard passed, and lists the gaps in the run's summary.
4. Four shards: unsharded, `gource.yml`'s coverage job took 14.7 to 17 minutes on a
   `windows-latest` runner. Each shard must build and run every test project that references one
   of its libraries, so shards repeat each other's tests and more of them would add runner
   minutes for little time saved. A shard's limit is 30 minutes.
5. **The job is not a required check of `master`.** A red run is a warning to whoever merges.
   Making it required is Stewart's decision, because it changes what may land on `master`.
6. `gource.yml`'s coverage job and `ci.yml` are unchanged.

## Consequences

- A gap in a pull request to `master` shows as a red check without anyone running a script.
- The thresholds stay where they were: the script's defaults and `CodeMetricsConfig.txt`.
- A library no test project references is not in any shard's JSON, so the final job fails.
