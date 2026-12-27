---
id: BL-3053
title: Fix three timing faults in the conformance tests that failed a trial release
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/SurlOnLoopback.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlMeetsSurlHttp2LimitsTests.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlMeetsSurlHttp3LimitsTests.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlLogsInToSurlOverSshTests.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlShakesHandsWithADelayedSurlTests.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlIsLoggedBySurlTests.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlUsesSurlOverFtpOnAUnixSocketTests.cs]
requirement: NFR-002
created: 2026-12-27
completed:
---
# BL-3053 — Fix three timing faults in the conformance tests that failed a trial release

## Goal

The three conformance tests that failed in trial release run 52132637999 (pull request 273) give the same answer on a slow or busy runner.

## Context

None of them concerns the change in that pull request, and the servers they test had not changed since the last passing run.

- **linux-x64**, `UpstreamCurlMeetsSurlHttp2LimitsTests.Upload_PastMaxFilesize_IsAnswered413AndNothingIsStored(True,True,22)`: curl exited 22 with `413 2` as expected, but `surl.Log` was read as soon as curl exited and did not hold "-byte body is past the upload limit" yet. The log arrives over the process's stderr. Other files read `surl.Log` at once in the same way; two already have their own `WaitForLogAsync`.
- **osx-x64**, `UpstreamCurlIsLoggedBySurlTests.LevelTrace_DumpsTheBytesToTheTraceFileWithThePasswordWithheld("--trace")`: `FreePort` finds a free port and gives it up before `surl` binds it. `surl` answered "(45) Could not bind http://127.0.0.1:49729/: Address already in use".
- **osx-x64**, `UpstreamCurlUsesSurlOverFtpOnAUnixSocketTests.Download_PassiveDataConnection_UpstreamCurlCannotResolveTheSocketPath("")`: curl looks the socket's path up as a host name and must exit 6. The lookup outlasted the runner's 30 seconds, so curl was stopped. Cause as read, not measured: the system resolver of the runner was slow to refuse the name.

## Acceptance criteria

- [ ] One shared wait for a log text, bounded and ending as soon as the text is there, replaces the separate copies, and every check that a running `surl`'s log contains a text uses it. A text that never comes still fails, and shows the log.
- [ ] No test in `UpstreamCurlIsLoggedBySurlTests` gives up a port before `surl` binds it, or a test that must name a port tries again with another when, and only when, `surl` says the address is in use.
- [ ] The passive FTP test does not depend on how fast the runner refuses a name, and still proves that curl does not get the file and why.
- [ ] No check is weakened or removed: each changed test still fails when the behaviour it proves is broken, shown once for each and written in the Notes.
- [ ] The changed classes pass three times in a row on this computer, and the CI or trial release run that passed them on Linux and macOS is named.

## Notes

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
