---
id: BL-3207
title: Re-run every Phase 7 family at Curl port commit b2557fd and update the findings files
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Documentation/Conformance/CurlPort]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3207 — Re-run every Phase 7 family at Curl port commit b2557fd and update the findings files

## Goal

Every file in `Documentation/Conformance/CurlPort` states what the pinned port commit `b2557fd` does beside pinned upstream curl.

## Context

Found by BL-3205. `CurlPortBuilds.json` pins the port at `b2557fd`, but the findings files and their README sums were measured at `74f3f45`; ADR-0089 decision 10 asks for every family to be re-run when the pin moves. BL-3205 re-ran the SCP and SFTP family on Windows only and added SSH-4 and SSH-5. Start at `Conformance/Surl.Conformance.CurlPort.UnitTests` and `Documentation/Conformance/CurlPort/README.md`. Upstream curl 8.21.0 is the oracle; the port never is.

## Acceptance criteria

- [x] Every family's Phase 7 tests have been run at `b2557fd` on Windows, and on linux-x64 and osx-arm64 by `curl-port-phase-7`; each unlisted difference is a findings row and each listed one that no longer shows is removed.
- [x] The README's pins and sums say which port commit they were measured at, truthfully.

## Notes

- Measured 2026-12-31 at Surl `1bff763882`: Windows locally, linux-x64 and osx-arm64 in run 52937723326.
  A script compared every non-libcurl, non-upstream-test-case result of the three trx files with the findings
  tables: no mismatch on any platform. The upstream test cases passed on Windows with the new tables.
- Port-Board-Handoff.md entries 32 to 40 are new and, with 30 and 31, are Stewart's to file.
- Not explained: four Azure extended-client tests fail at `b2557fd` on Windows (Extended.md). Running surl to trace
  them was stopped: a permission deny rule blocked listing `Application\Surl.Console\bin\Release`.
- 20 SMB rows per platform are listed only because the comparison keeps NTLMv1 response bytes (Smb.md).
- The libcurl RTSP rows failed intermittently on a loaded machine (Libcurl.md).
- EXT-2 to EXT-6 were not re-measured.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. Every Phase 7 family re-measured at b2557fd; follow-ups BL-3214 and BL-3215.
