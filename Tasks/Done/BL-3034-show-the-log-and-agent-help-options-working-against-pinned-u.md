---
id: BL-3034
title: Show the log and agent help options working against pinned upstream curl
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlIsLoggedBySurlTests.cs]
requirement: FR-031
created: 2026-12-26
completed: 2026-12-26
---
# BL-3034 — Show the log and agent help options working against pinned upstream curl

## Goal

FR-031, FR-034 and FR-035 can leave `Draft`: tests run the real `surl` with its log and agent help options while pinned upstream curl makes requests.

## Context

The three requirements say `Draft (no test against upstream curl yet)`. Only `Surl.Console.UnitTests` covers the options. `--aihelp` serves no request, so its proof is that curl completes an example the help prints.

## Acceptance criteria

- [x] For each log level, a test runs `surl`, has pinned upstream curl fetch a file, and asserts what the log holds and leaves out, including that no password appears at any level.
- [x] A test asserts that `--log-file` receives the log stream, is appended to, and that a file that cannot be opened gives the documented exit code.
- [x] A test takes at least one request example from `surl --aihelp` output, runs its server, and pinned upstream curl completes it.
- [x] The Notes name the test that proves each of the three requirements (the requirements table is changed by the closing document task).

## Notes

All tests are in `Conformance/Surl.Conformance.UnitTests/UpstreamCurlIsLoggedBySurlTests.cs` (21 cases, pinned reference curl, Windows; no production change).

- FR-031: `LevelNone_WritesNothingWhileCurlFetches`, `LevelError_WritesNothingForASuccessfulFetch`, `LevelInfo_HoldsTheListeningLineWarningsAndOpenLineButNoBytes`, `LevelVerbose_HoldsEveryLineWithThePasswordWithheld`, `LevelTrace_DumpsTheBytesToTheTraceFileWithThePasswordWithheld`, `LogLevelTrace_DumpsTheBytesToTheLogStreamWithThePasswordWithheld`, `RefusedLogin_LeavesThePasswordOutOfTheTraceAndTheLog`. Not re-proven against curl (unit tests only): last level option wins, case-insensitive words, a bad word exiting 2.
- FR-034: `LogFile_ReceivesTheLogStreamAndIsAppendedToByEachRun`, `LogFileDash_WritesTheLogStreamToStandardOutput`, `FileThatCannotBeOpened_ExitsCouldNotWriteFileBeforeListening`, `FileThatCannotBeOpenedUnderSilent_ExitsCouldNotWriteFileAndSaysNothing`.
- FR-035: `AiHelpExample_ItsSurlServesAndCurlCompletesItsRequest` (the `http` topic's "Serve HTTP" and "POST /orders" examples, command lines parsed from `--aihelp http`).
- Passwords: ADR-0182 decision 3 says "Redaction is by default and every level (`-v` included)", and `--aihelp logging` says the log "withholds the passwords and tokens a client sends, at every level". So `trace` shows `Authorization: Basic ****`; the tests found neither the password nor its Basic base64 at any level, including refused logins (401, 403). No defect.
- Not run with `SURL_EXECUTABLE` set, so the test's published-binary path is unrun (pointing it at a `bin/` build was refused by a deny rule).

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Added the 21 integration tests; all pass on Windows.
- 2026-12-26: Doing -> Done. surl's log options and aihelp examples are proven against pinned upstream curl
