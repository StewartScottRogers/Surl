---
id: BL-3203
title: Pin upstream curl's chown and chgrp answer per platform in the SFTP quote tests
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlTransfersFilesWithSurlOverSftpTests.cs, Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortBesideUpstreamCurlOverSshTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3203 — Pin upstream curl's chown and chgrp answer per platform in the SFTP quote tests

## Goal

The SFTP `chown` and `chgrp` quote tests pass in CI on Windows, Linux and macOS, each platform pinning what upstream curl does there.

## Context

Found by CI run 52915085151 (factory/phase-1, commit 7c4bab984b); it blocks merges to `master`. `UpstreamCurlTransfersFilesWithSurlOverSftpTests.Quote_AcceptedOrFailureAllowed_DownloadsTheFile` fails on ubuntu-latest and macos-latest for `chown 1000 /a.txt` and `chgrp 1000 /a.txt`: curl exits 21 with `curl: (21) Syntax error: chown uid not a number`. It passes on Windows. BL-3114 added the rows expecting 0.

Likely cause, to verify against `curl-8_21_0` `lib/vssh` before pinning: curl refuses the number itself where `ULONG_MAX` is 64-bit, so this is upstream's behaviour and not a `surl` defect. If it is a `surl` defect, fix `surl` instead. Windows keeps exit 0; other platforms get their own test method (CLAUDE.md, "Tests pass on Windows, Linux and macOS"). Check the mirrored Curl port test and `Documentation/Conformance/Conformance-Off-Windows.md`, which names these methods.

## Acceptance criteria

- [x] Each platform's answer for `chown` and `chgrp` is pinned in its own test, with the cause recorded in the test's comment or an ADR amendment.
- [x] `dotnet build -warnaserror` is clean and the two test files pass with `dotnet test` on Windows.
- [x] A `ci.yml` run of `factory/phase-1` passes the Conformance tests on ubuntu-latest and macos-latest.

## Notes

- 2026-12-31: After BL-3205, the two files pass on Windows (Conformance 51 passed, 2 skipped for platform; Curl port 77 passed, 8 skipped) and the build is clean. CI run 52921290418 (commit `686ee12f`) passed on all three systems; its trx files show the changed Conformance rows passing on ubuntu-latest and macos-latest. The mirrored Curl port rows do not run in CI, which has no port build.

- Cause, confirmed in `curl-8_21_0`: `lib/vssh/libssh2.c` calls `curlx_str_number(&p, &uid, ULONG_MAX)`, and `max` is a signed 64-bit `curl_off_t`. Where `long` is 64-bit, `ULONG_MAX` becomes -1 and `str_num_base` (`lib/curlx/strparse.c`) refuses every number. Upstream behaviour, not a `surl` defect. `*chown` and `*chgrp` still exit 0 there.
- On Windows the build is clean, the changed rows pass in both files, and the Conformance file's rows pass. The second box stays unticked: five host key and KEXINIT tests in the Curl port file fail on this machine, the same five with that file as it was before this task. Filed as BL-3205.
- `Conformance-Off-Windows.md` records one past run and is unchanged. The `SITE CHOWN` text goes to the server as written, so curl parses no number there; the `statvfs` and PROXY tests were in run 52915085151 and passed on all three platforms.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-31: Doing -> Blocked. Needs a ci.yml run of factory/phase-1 to pass the Conformance tests on ubuntu-latest and macos-latest (third box); the coordinator dispatches it. The second box waits on BL-3205.
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. The SFTP chown and chgrp quote tests pin each platform and pass in CI (run 52921290418)
