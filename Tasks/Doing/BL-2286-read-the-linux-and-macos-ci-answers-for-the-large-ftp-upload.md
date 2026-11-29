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
completed:
---
# BL-2286 — Read the Linux and macOS CI answers for the large FTP uploads past --max-filesize

## Goal

The two 64 MiB FTP upload tests BL-2205 added assert the exit code each pinned Linux and macOS upstream curl build is shown to give by a CI run.

## Context

BL-2205 added `Upload_LargeFilePastMaxFilesize_ExitsRemoteDiskFullAndWritesNothing` and `Upload_LargeFilePastMaxFilesizeOverExplicitTls_ExitsRemoteDiskFullAndWritesNothing` to `Conformance/Surl.Conformance.UnitTests/UpstreamCurlUploadsToSurlOverFtpTests.cs`, both asserting exit 70, measured with the Windows reference build only. `.github/workflows/ci.yml`'s "Conformance tests" step runs them on Linux and macOS, where nobody had measured the answer (ADR-0052 Amendment 1: 70 needs the rest of the upload drained within the two-second lingering close, else curl exits 55). CI does not run on a push to `factory/**`, so dispatch it on the shift branch once it holds BL-2205 (`.claude/skills/task-board/dispatch-workflow.ps1`).

## Acceptance criteria

- [ ] A `CI` run of a commit holding BL-2205 is named in this task's Log with the two tests' result on the Linux and on the macOS leg.
- [ ] Where a platform's exit code is not 70, that platform's answer is pinned in its own test (`[OSCondition]`) and the cause is recorded under Notes; where both give 70, the Log says so and no test changes.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
