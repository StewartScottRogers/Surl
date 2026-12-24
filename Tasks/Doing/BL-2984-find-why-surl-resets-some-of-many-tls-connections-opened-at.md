---
id: BL-2984
title: Find why Surl resets some of many TLS connections opened at once
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests, Foundation/Surl.Core.UnitLibrary, Foundation/Surl.Core.UnitTests, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-23
completed:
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

- [ ] The Notes name the cause with evidence, or say what was ruled out and how, without presenting a guess as the cause.
- [ ] If surl or the test runner closed the connections, that is fixed, and a test that fails without the fix pins it.
- [ ] A connection surl accepts and then drops before an exchange opens leaves a note in the server log.
- [ ] Case 3207 stays on the passing list, and no blanket retry is added.
- [ ] Coverage of each changed library stays at 100%.

## Notes

## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
