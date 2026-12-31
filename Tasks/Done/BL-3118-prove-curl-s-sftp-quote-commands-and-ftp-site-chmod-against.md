---
id: BL-3118
title: Prove curl's SFTP quote commands and FTP SITE CHMOD against surl
priority: Low
assignee: Claude
pipeline: direct
depends-on: [BL-3110, BL-3113, BL-3114, BL-3115, BL-3117]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlTransfersFilesWithSurlOverSftpTests.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlUploadsToSurlOverFtpTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3118 — Prove curl's SFTP quote commands and FTP SITE CHMOD against surl

## Goal

Pinned upstream curl 8.21.0 succeeds with SFTP `statvfs`, `ln`, `symlink`, `chown`, `chgrp` and FTP `SITE CHMOD` against `surl`.

## Context

Part of BL-3090, last part. `UpstreamCurlTransfersFilesWithSurlOverSftpTests.Quote_Unsupported_Exits21` still expects 21
for five of these. `Documentation/Conformance/Conformance-Off-Windows.md` names that method and a test fails on a
document naming a missing test, so keep the method name with a remaining refused row or fix the check another way.
`TestCategory=Integration`. A product defect found here is filed as a new task.

## Acceptance criteria

- [x] Each of the five SFTP commands exits 0 with the options ADR-0241 and ADR-0242 require.
- [x] A link made with `ln` downloads its target's bytes, and `symlink` without the links option exits 21.
- [x] `-Q "SITE CHMOD 644 a.txt"` over `ftp` exits 0 with `--allow-uploads` and 21 without.
- [x] The two test files pass with `dotnet test` on Windows, and the fast tests pass.

## Notes

- BL-3110 and BL-3113 to BL-3117 had already added the rows for the five SFTP commands, the links and `SITE CHMOD`.
  This task added only `Quote_StatVfsWithUploadsOff_DownloadsTheFile` (ADR-0241 decision 6: `statvfs` needs a login only).
- Both files: 67 passed, 0 failed, with the pinned curl 8.21.0 on Windows. No product defect found.
- `Quote_Unsupported_Exits21` keeps its name, with the `ln` and `symlink` rows without the links option.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Live rows prove curl's SFTP statvfs, ln, symlink, chown, chgrp and FTP SITE CHMOD against surl
