---
id: BL-2984
title: Find why Surl resets some of many TLS connections opened at once
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitTests, Documentation/Planning/Decisions, Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests, Foundation/Surl.Core.UnitLibrary, Foundation/Surl.Core.UnitTests, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-23
completed: 2026-12-23
---
# BL-2984 — Find why Surl resets some of many TLS connections opened at once

## Goal

A client that opens many TLS connections to surl at once has none of them reset, so upstream case 3207 passes on every linux-x64 run.

## Context

Found on pull request 253, CI run 51485349862, job "Upstream test cases (ubuntu-latest)", at 33ebdd947. `test3207 fail data: line 89 differs`: 1,504 of 1,505 cases passed, and the case is on the linux-x64 passing list. Its client `lib3207` runs 16 threads, each making 8 HTTPS connections one after another.

From the run's `upstream-test-case-failures.linux-x64.txt` artifact and the job log:

- curl ended with 35. Five threads failed during the TLS handshake: four `OpenSSL SSL_connect: Connection reset by peer`, one `unexpected eof while reading`.
- 103 requests were answered 200, and surl logged exactly 103 exchanges, each with a completed handshake. It logged nothing about the five that were reset: no exchange, no refusal, no failed handshake. So they were closed before an exchange was opened, or by something that writes no note.
- `localhost` resolved to `::1` first, which refused; curl then used `127.0.0.1`, where surl listened.

BL-2980, the change under test, only adds log text after a failure and is not the likely cause: the job passed on about 25 earlier runs, among them 77e827b87. BL-1414 was another intermittent exit 35 in this job; its cause was a port shared by two listeners. Places to start: `AcceptRace.cs`, `TcpConnectionListener.cs` and `AcceptedSocketReading.cs` in `Foundation/Surl.Networking.UnitLibrary`, the accept loop in `Foundation/Surl.Core.UnitLibrary/ServingEngine.cs`, and how the test project starts and stops its server halves.

## Acceptance criteria

- [x] The Notes name the cause with evidence, or say what was ruled out and how, without presenting a guess as the cause.
- [x] If surl or the test runner closed the connections, that is fixed, and a test that fails without the fix pins it.
- [x] A connection surl accepts and then drops before an exchange opens leaves a note in the server log.
- [x] Case 3207 stays on the passing list, and no blanket retry is added.
- [x] Coverage of each changed library stays at 100%.

## Notes

**Cause: the test runner's port draw, not surl's accept path.** `UpstreamTestCaseServerHalves.StartAsync` bound every
listener on port 0, started serving, and only then asked the port registry whether another live case held one of the
numbers; if so it disposed the whole set and drew again. Between the two, a `[::1]` listener stood on a number a running
case held on `127.0.0.1`. A client of that case tries `[::1]` first, connected to it, and was reset when it was disposed.
Its notes were discarded with it, so nothing was logged. `UpstreamTestCaseTlsSrpServerHalf.Start` did the same.

Observed:
- The failing run's stderr has 108 `Trying [::1]:45327`, 103 `connect to ::1 port 45327 ... Connection refused`,
  103 `Trying 127.0.0.1:45327` and 103 connections established there. So the 5 failed connections were not refused on
  `::1`: something accepted them there, and the case binds nothing on `::1` for that port.
- On Linux (Docker, .NET SDK 10.0 image, WSL2 kernel 6.6, the three pinned builds verified by SHA-256) one full run of
  the old code discarded 249 draws; 97 of them had a `::1` listener on a number a live case held.

Inferred: that one of those discarded listeners took the 5 connections in CI run 51485349862. It was not reproduced:
case 3207 alone passed 598 of 600 times (the 2 failures were the harness's own, each copy having its own registry, and
ended `wrong version number`), and no full run caught a discarded draw serving an exchange.

Ruled out for surl: listen backlog (`Socket.Listen()` asks for the maximum, `somaxconn` 4096, 16 clients at once); a
connection limit refusal (it writes a note, there was none); an exchange that failed to open (exchange IDs 1 to 103 had
no gap). The silent drops surl did have (an absorbed accept failure, a release at stop, the macOS Unix accept) are now
noted, ADR-0022 Amendment 1.

Fix: `UpstreamTestCasePortRegistry.Reserve` hands each case its port numbers before anything binds them, from
20000-29999, below every platform's ephemeral range. `UpstreamTestCasePortCollisions` is gone. Tests that fail when the
halves bind port 0 again: `StartAsync_ListensOnlyOnTheNumbersTheRegistryGaveBeforeAnythingWasBound`,
`StartAsync_ANumberTheRegistryGaveIsInUse_DrawsAgain` and the two `Start_...InUse...` TLS-SRP tests.
Fixed code, Linux: three full runs, 1505 passed each, 3207 among them.
## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
- 2026-12-23: Doing -> Done. The upstream test runner binds each case's listeners on numbers reserved before binding, so a rejected draw can no longer reset another case's connections; surl notes dropped connections
