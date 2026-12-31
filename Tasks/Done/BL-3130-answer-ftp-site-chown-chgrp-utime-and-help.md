---
id: BL-3130
title: Answer FTP SITE CHOWN, CHGRP, UTIME and HELP
priority: Low
assignee: Claude
pipeline: protocol
depends-on: [BL-3110, BL-3111]
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests, Conformance/Surl.Conformance.UnitTests/UpstreamCurlUploadsToSurlOverFtpTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3130 — Answer FTP SITE CHOWN, CHGRP, UTIME and HELP

## Goal

`SITE CHOWN`, `CHGRP`, `UTIME` and `HELP` are answered as ADR-0241 decision 5 says.

## Context

ADR-0241 decisions 4 and 5. BL-3110 builds `SITE CHMOD`; BL-3111 keeps owners. Curl sends them with `-Q`.

## Acceptance criteria

- [x] Each command and each refusal of ADR-0241 decision 5 has a test with its exact reply line.
- [x] Without `--allow-uploads` each is `550 Not permitted` and nothing changes.
- [x] A changed owner publishes `OwnerChanged` with the exchange's ID.
- [x] An `Integration` test shows pinned upstream curl exits 0 with `-Q "SITE CHOWN 1000 a.txt"`.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass and `Measure-CodeQuality.ps1` reports no failing member for each library touched.

## Notes

- Built in `FtpCommandResponder.Site.cs`. `SITE UTIME` refuses a time before 1970 (501); added to ADR-0241 decision 5.
- Pinned curl 8.21.0 exits 0 for `-Q "SITE CHOWN 1000 a.txt"` (`Quote_SiteChown_ExitsZeroWithUploadsAllowed`). Coverage: 0 failing members.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. surl answers FTP SITE CHOWN, CHGRP, UTIME and HELP with --allow-uploads
