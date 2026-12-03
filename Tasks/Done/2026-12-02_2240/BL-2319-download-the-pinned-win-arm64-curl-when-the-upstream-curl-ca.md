---
id: BL-2319
title: Download the pinned win-arm64 curl when the upstream-curl cache restores without it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/actions/upstream-curl/action.yml]
requirement: none
created: 2026-12-02
completed: 2026-12-02
---
# BL-2319 — Download the pinned win-arm64 curl when the upstream-curl cache restores without it

## Goal

The `upstream-curl` composite action ends with the pinned curl at its `defaultPath` on
every runner, even when `actions/cache` reports a hit but restores no file there, so the
release workflow's "Conformance against the published win-arm64" job gets past
"Verify the upstream curl build".

## Context

- Failing run: release workflow run 46947060489, job 143715489231 ("Conformance against
  the published win-arm64", runner `windows-11-arm`), on commit `69cff90` (pull request
  #170, merged 2026-12-02). Error:
  `C:\UpstreamCurl\static-curl-8.21.0-windows-aarch64\curl.exe does not exist.`
- What the log shows: "Restore the upstream curl build" (`actions/cache@v4`, key
  `upstream-curl-win-arm64-AC672E4AF690B313C58CFB63537783604A7F28BF681CEA55B21F880D55D9736E`,
  path `C:\UpstreamCurl\static-curl-8.21.0-windows-aarch64`) reported a cache hit and
  extracted a ~4 MB entry with `tar ... -P -C D:/a/Surl/Surl`. Both download steps were
  then skipped (`cache-hit == 'true'`), and the verify step found no `curl.exe` at the
  pinned path. So the cached entry does not put the file where the pin says, whether it
  was saved with a different path layout or the restore puts it under the workspace on
  a drive other than `C:`.
- The action is `.github/actions/upstream-curl/action.yml`: the steps "Restore the
  upstream curl build", "Download the upstream curl build (Windows)" and "Verify the
  upstream curl build". The pin is the `win-arm64` row of `UpstreamCurlBuilds.json`
  (BL-361; stunnel/static-curl 8.21.0, `curl-windows-aarch64-8.21.0.tar.xz`). The
  matrix row is in `.github/workflows/release.yml` (`rid: win-arm64`).
- In the same run, the five other conformance jobs passed, including linux-arm64, osx-arm64
  and osx-x64. `ci.yml` was green on Windows, Linux and macOS for the same commit.

## Acceptance criteria

- [x] `action.yml` decides whether to download by whether the pinned file exists at
      `steps.pin.outputs.path` after the restore, not by `cache-hit` alone, on both the
      Windows and non-Windows download steps.
- [x] The verify step still checks the file's SHA-256 against the pin before anything runs
      it (ADR-0016 decision 4). A mismatch still fails the job and is never re-pinned.
- [x] Dispatching the release workflow (or the workflow that runs the win-arm64
      conformance job) on the shift branch with `dispatch-workflow.ps1`: the
      "Conformance against the published win-arm64" job gets past "Verify the upstream
      curl build". Record the run ID in the Log.
- [x] No other cache key, matrix row or pin changes.

## Notes

- Deleting the bad cache entry by hand would fix this one run but not the action's
  trust in `cache-hit`; this task fixes the action. Deleting a cache entry is not needed.
- If a fresh save keeps landing outside `C:\` on `windows-11-arm`, a second fix is to give
  the cache a path the restore puts back in place (or a key suffix such as `-v2`). Keep it
  to `action.yml`.

- Done 2026-12-02: added a "Check the restored upstream curl build" step (id `restored`, pwsh, writes `present=true|false`) after the cache restore; both download steps now run `if: steps.restored.outputs.present != 'true'`. Verify step untouched, so the SHA-256 check still gates everything. Only the reference-build steps changed; the OpenLDAP and Debug caches are as before.
- Remaining: the dispatch criterion. The lane cannot push, so the change is not on the shift branch yet and a dispatch now would run the old action. After the shift integrates this commit, dispatch `release.yml` on the shift branch with `dispatch-workflow.ps1 -Id BL-2319 -Workflow release.yml -Ref <shift branch>`, then Block with `run:<id>`.

## Log

- 2026-12-02: Created.
- 2026-12-02: Filed from pull request #170's release run 46947060489, where the win-arm64 conformance job found no pinned curl after a cache hit.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Backlog. action.yml fix written; the CI dispatch needs it pushed to the shift branch first, so a later run dispatches release.yml after integration
- 2026-12-02: Release run 46990383799 on 40acd8f (pull request #171) passed "Conformance against the published win-arm64"; no dispatch was needed, the frozen pull request's own release run covered it.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. The upstream-curl action downloads the pinned curl whenever the restored cache lacks it; win-arm64 conformance passed in release run 46990383799
