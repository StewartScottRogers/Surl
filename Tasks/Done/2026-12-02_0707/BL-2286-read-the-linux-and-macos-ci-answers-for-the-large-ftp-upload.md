---
id: BL-2286
title: Read the Linux and macOS CI answers for the large FTP uploads past --max-filesize
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2205]
touches: [Conformance/Surl.Conformance.UnitTests]
requirement: NFR-017
created: 2026-11-29
completed: 2026-11-29
---
# BL-2286 — Read the Linux and macOS CI answers for the large FTP uploads past --max-filesize

## Goal

The two 64 MiB FTP upload tests BL-2205 added assert the exit code each pinned Linux and macOS upstream curl build is shown to give by a CI run.

## Context

BL-2205 added `Upload_LargeFilePastMaxFilesize_ExitsRemoteDiskFullAndWritesNothing` and `Upload_LargeFilePastMaxFilesizeOverExplicitTls_ExitsRemoteDiskFullAndWritesNothing` to `Conformance/Surl.Conformance.UnitTests/UpstreamCurlUploadsToSurlOverFtpTests.cs`, both asserting exit 70, measured with the Windows reference build only. `.github/workflows/ci.yml`'s "Conformance tests" step runs them on Linux and macOS, where nobody had measured the answer (ADR-0052 Amendment 1: 70 needs the rest of the upload drained within the two-second lingering close, else curl exits 55). CI does not run on a push to `factory/**`, so dispatch it on the shift branch once it holds BL-2205 (`.claude/skills/task-board/dispatch-workflow.ps1`).

## Acceptance criteria

- [x] A `CI` run of a commit holding BL-2205 is named in this task's Log with the two tests' result on the Linux and on the macOS leg.
- [x] Where a platform's exit code is not 70, that platform's answer is pinned in its own test (`[OSCondition]`) and the cause is recorded under Notes; where both give 70, the Log says so and no test changes.

## Notes

- Dispatched `CI` run 46294115038 on `factory/phase-1` at commit `c6ce494ec`, which holds BL-2205's
  `b7fd56229` (`git merge-base --is-ancestor` exit 0):
  https://github.com/StewartScottRogers/Surl/actions/runs/46294115038
- Dispatched with `attempts=2`, chosen so the Linux and macOS legs publish `.trx` artifacts naming
  each test's outcome (a plain run lists no passing test by name), and so each platform's answer,
  which depends on timing (ADR-0052 Amendment 1), is sampled twice.
- To read it: `gh run download 46294115038 --pattern "test-results-*" --dir <new empty directory>`,
  then look up both `Upload_LargeFilePastMaxFilesize...` tests in each `.trx`. `Passed` means
  exit 70; `NotExecuted` means no pinned build was obtained and proves nothing. For a failure, read
  the exit code curl gave from the failure message.
- Read on 2026-11-29. All eight results are `Passed`, each test's message ending `exited 70`. The
  build named in each message is the pinned reference build of that platform in
  `UpstreamCurlBuilds.json`: Linux `153CA463...9A4E45`, macOS `04E0E69B...F766EEBF`. Whole-test
  durations, attempt 1 then 2:

  | Leg | Plain | Explicit TLS |
  | --- | --- | --- |
  | `ubuntu-latest` | 1.14 s, 0.86 s | 1.27 s, 1.07 s |
  | `macos-latest` | 0.36 s, 0.23 s | 2.00 s, 1.66 s |

- No platform differs from Windows, so no test changes and ADR-0052 needs no per-platform answer.
  ADR-0052 Amendment 1's "Linux and macOS were not measured" is about its `Record-CurlExchange.ps1`
  table, which this task did not run on either platform; it is left as written.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Dispatched CI run 46294115038 (`attempts=2`) on `factory/phase-1` at `c6ce494ec`.
- 2026-11-29: Doing -> Blocked. Waiting for run:46294115038 (ci)
- 2026-11-29: Blocked -> Backlog. Run 46294115038 completed: success; read it with gh run view 46294115038
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: CI run 46294115038 (commit `c6ce494ec`, holds BL-2205's `b7fd56229`): both `Upload_LargeFilePastMaxFilesize...` tests Passed with curl exit 70 on `ubuntu-latest` and `macos-latest`, attempts 1 and 2. Both platforms give 70, so no test changes.
- 2026-11-29: Doing -> Done. Linux and macOS upstream curl builds are shown by CI run 46294115038 to exit 70 on both large FTP uploads past --max-filesize, as on Windows; no test change
