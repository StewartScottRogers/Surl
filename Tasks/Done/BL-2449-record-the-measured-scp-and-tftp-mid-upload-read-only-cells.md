---
id: BL-2449
title: Record the measured SCP and TFTP mid-upload read-only cells in ADR-0198
priority: low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0198-a-read-only-file-is-found-by-the-content-store-before-an-upload-and-refused-by-every-protocol.md]
requirement: none
created: 2026-12-07
completed: 2026-12-07
---
# BL-2449 — Record the measured SCP and TFTP mid-upload read-only cells in ADR-0198

## Goal

ADR-0198 records the measured upstream curl outcomes for SCP and TFTP when a file is marked read-only mid-upload, instead of listing them as unmeasured.

## Context

The 2026-12-07 conformance audit measured both cells with pinned upstream curl 8.21.0 (reference build, `C:\Program Files\Git\mingw64\bin\curl.exe`, SHA-256 `0E773709…8778`):
- SCP, file marked read-only mid-upload: curl exits 0 and the file is unchanged.
- TFTP, file marked read-only mid-upload (16 MiB, no rate limit): curl exits 69 and the file is unchanged.

Both agree with what Surl does. ADR-0198 lists them as unmeasured.

## Acceptance criteria

- [x] ADR-0198 gives both cells as measured, with the curl build, date and exit code, as an amendment or in place of the "unmeasured" wording.
- [x] Nothing else in ADR-0198 changes.

## Notes

## Log

- 2026-12-07: Created.
- 2026-12-07: Backlog -> Doing.
- 2026-12-07: Doing -> Done. ADR-0198 records the measured SCP and TFTP mid-upload read-only cells
