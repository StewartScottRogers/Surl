---
id: BL-2849
title: Find and fix the intermittently failing Surl.Extended.Protocol.WebTransport unit tests
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2849 — Find and fix the intermittently failing Surl.Extended.Protocol.WebTransport unit tests

## Goal

`Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests` passes every time, alone and under the load of the whole fast suite. The tests that failed intermittently are named, and the race behind each is removed.

## Context

- Seen twice on 2026-12-11:
  - In BL-2660's lane, `Surl.Extended.Protocol.WebTransport.UnitTests` failed once in a whole fast-suite run, then passed 295/295 on an immediate rerun. The failing test's name was not kept.
  - BL-2731's lane saw one unidentified `Failed!` line in a full run that passed on rerun. It may be the same test.
- Earlier work: BL-2272 (Done, archived in `Tasks/Done/2026-11-29_1204/`) fixed one such failure in `WebTransportSessionTests.cs`. There, a wait (`UntilAsync`) ended on a condition that could hold before the state the assertions read had arrived. Read its `## Notes` first: the same pattern may remain in other tests (`WebTransportSessionTests.ClosingWrites.cs`, `WebTransportSessionTests.MatrixRows.cs`, `WebTransportProtocolServerTests.cs`, `WebTransportConnectFaultTests.cs`, `WebTransportDatagramEchoQueueTests.cs`) and in `UnitTestWebTransport.cs`.
- How to find it:
  1. Run the project repeatedly, 30 to 50 times, with `dotnet test Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests --no-build --filter "TestCategory!=Integration"` in a PowerShell loop, and keep the `.trx` (`--logger trx`) of every failing run.
  2. Run it again under parallel load, for example two or three copies at once, or beside another big test project, because both sightings were in whole-suite runs.
  3. From the failing test and its assertion, find the race. It is either the test's wait or real ordering in the server (`Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary`). Show which, as BL-2272 did, with a temporary delay. Remove the delay before committing.
- The fix: time from an injected `TimeProvider` (the project has `UnitTestTimerRecordingClock`), no `Thread.Sleep`, no `Task.Delay` in a test, and no wait that ends before the state it guards exists. If the server is at fault, add a unit test that fails deterministically without the fix.
- If 50 plain runs and 20 loaded runs show no failure, record that and the run counts in `## Notes`. Then review every wait in the project for BL-2272's pattern and fix any that can end early. Do not report it fixed without evidence.

## Acceptance criteria

- [ ] `## Notes` names each test that failed, its assertion and message, and how many of how many runs failed, plain and under load, before the fix.
- [ ] `## Notes` states the cause of each failure (the test's wait or the server's ordering) and how it was shown.
- [ ] If the server was at fault, a unit test fails deterministically before the fix and passes after it. If only tests were at fault, no production file changes.
- [ ] After the fix, 50 consecutive runs of the project and 20 runs under parallel load all pass. `## Notes` gives the loop used and the counts.
- [ ] No test in the project calls `Thread.Sleep`, and no test waits on wall-clock time where an injected `TimeProvider` can be advanced instead (`grep` result in `## Notes`).
- [ ] `dotnet build Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests -warnaserror` is clean, the fast tests pass, and if production code changed, `Surl.Extended.Protocol.WebTransport.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
