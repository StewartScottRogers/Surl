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
completed: 2026-12-27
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

- [x] One shared wait for a log text, bounded and ending as soon as the text is there, replaces the separate copies, and every check that a running `surl`'s log contains a text uses it. A text that never comes still fails, and shows the log.
- [x] No test in `UpstreamCurlIsLoggedBySurlTests` gives up a port before `surl` binds it, or a test that must name a port tries again with another when, and only when, `surl` says the address is in use.
- [x] The passive FTP test does not depend on how fast the runner refuses a name, and still proves that curl does not get the file and why.
- [x] No check is weakened or removed: each changed test still fails when the behaviour it proves is broken, shown once for each and written in the Notes.
- [x] The changed classes pass three times in a row on this computer, and the CI or trial release run that passed them on Linux and macOS is named.

## Notes

Only tests changed.

- **Log wait.** `SurlOnLoopback.WaitForLogAsync` (and `WaitUntilAsync` under it) asks every 20 ms for at most 30 s
  and fails showing surl's log. It replaces the copies in the HTTP/3 and SSH login classes, the loop in
  `SshLogNotes.WaitForNegotiatedAlgorithmsAsync`, and every immediate `Contains(surl.Log, ...)`, including one in
  `Surl.Conformance.CurlPort.UnitTests`.
- **`--log-file -` waited for nothing.** `LogFileDash_...` waited for "ended" on stderr while the log went to stdout,
  so it spent its whole 30 s and then passed. It now waits on both streams and takes about a second.
- **Ports.** surl listens on port 0 and the test reads the `Listening on` line. Only `-s`, `--log-level none` and
  `error` write no such line: there the test names a port and, when surl exits 45 with "Address already in use" (or
  says nothing, under `-s`), makes the run again with another. Under `-s` the exit code is all surl says. curl is
  given `--max-time 10 --retry-max-time 10`, so a holder of the port that never answers cannot use up the runner's 30 s.
- **Passive FTP.** `--max-time 10`: exit 6 where the resolver refused the socket path first, exit 28 where it was still
  looking it up. `--connect-timeout` does not cover the data connection (`lib/multi.c`, `Curl_is_connecting` is
  `mstate < MSTATE_DO`, curl 8.21.0). Both codes require the `227`/`229` reply, the `Connecting to <socket path>` line
  and no downloaded byte; 6 also requires `Could not resolve host`, 28 `timed out after`. On Windows EPSV's failed
  lookup is followed by a second one for PASV, which is why only the default row was slow enough to fail on macOS.
- **Each changed test can fail** (temporary breaks, never committed): a suffix no log holds on every waited-for text
  (all changed HTTP/2, HTTP/3, SSH login, delayed-handshake and gRPC-Web tests failed); a surl note that is never
  written (`Login_Password_...` failed); `-P 127.0.0.1` on the passive FTP rows (both failed, curl got the file);
  `--max-time 0.5` passed through the exit 28 branch and failed with its expected text changed; the silent rows run
  verbose, the clear-text login not allowed, the refused login expected to exit 0, an openable log path and a changed
  example answer (every changed log test failed). With the first port held by another listener the four silent rows
  passed; with one attempt only, they failed showing "Address already in use".
- **Seen on Windows, not from this change:** in 3 of about fifteen runs
  `Upload_SilentPastIdleTimeout_IsDiscardedLeavingNoPartialUpload` got exit 55 (`ERR_IDLE_CLOSE`) for 28, and in 1
  `HostKey_NotInKnownHosts_Exits60` got exit 2 (`Unable to exchange encryption keys`) for 60. Neither test's code
  changed; neither cause was investigated.
- 2026-12-27 (coordinator): the six classes three times in a row at `78ebf0390`: runs 1 and 3 had 66 passed, 4 skipped, 0 failed; run 2 failed `Login_CompressedSsh_NegotiatesZlibAndDownloadsTheFile("sftp")` with libssh2's key exchange defect (BL-3054, ADR-0062), not one of the three faults here. To be repeated once BL-3055 has landed.
- 2026-12-27 (coordinator): the six classes three times in a row at `fbc4bca76`: 66 passed, 4 skipped, 0 failed each time. Trial release run 52151691234 (pull request 274, `78ebf0390`): the conformance job on osx-x64 had 868 passed, 0 failed; on linux-x64 938 passed and 1 failed, the PHP memcached client test (BL-3059), which none of the three concerns.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Blocked. Waiting for the CI and trial release of the coordinator's next pull request
- 2026-12-27: Blocked -> Doing.
- 2026-12-27: Doing -> Done. The three conformance tests give the same answer on slow runners; passed on Windows, Linux and Intel Mac.
