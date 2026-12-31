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
completed:
---
# BL-3130 — Answer FTP SITE CHOWN, CHGRP, UTIME and HELP

## Goal

`SITE CHOWN`, `CHGRP`, `UTIME` and `HELP` are answered as ADR-0241 decision 5 says.

## Context

ADR-0241 decisions 4 and 5. BL-3110 builds `SITE CHMOD`; BL-3111 keeps owners. Curl sends them with `-Q`.

## Acceptance criteria

- [ ] Each command and each refusal of ADR-0241 decision 5 has a test with its exact reply line.
- [ ] Without `--allow-uploads` each is `550 Not permitted` and nothing changes.
- [ ] A changed owner publishes `OwnerChanged` with the exchange's ID.
- [ ] An `Integration` test shows pinned upstream curl exits 0 with `-Q "SITE CHOWN 1000 a.txt"`.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass and `Measure-CodeQuality.ps1` reports no failing member for each library touched.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
