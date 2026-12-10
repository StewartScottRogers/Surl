---
id: BL-2530
title: Keep event pumps and the UDP receive loop from failing silently
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Console/WriteOutPrinter.cs, Application/Surl.Console/CommandLineRunner.cs, Application/Surl.Console.UnitTests, Foundation/Surl.Networking.UnitLibrary/DatagramDemultiplexer.cs, Foundation/Surl.Networking.UnitTests, Foundation/Surl.Core.UnitLibrary/SurlEventSubscription.cs, Foundation/Surl.Core.UnitTests]
requirement: none
created: 2026-12-10
completed:
---
# BL-2530 — Keep event pumps and the UDP receive loop from failing silently

## Goal

A failure inside `-w` printing, an event filter or the UDP receive loop is reported once and never ends the process
with an unhandled exception, loses the run's exit code, or leaves a UDP stand-in silently not answering.

## Context

From the 2026-12-10 silent-failure audit (read from code; reproduce each with a test first):
3. `Surl.Console/WriteOutPrinter.cs:37-60` with `CommandLineRunner.cs:285-295`: `PumpAsync` has no catch; a closed pipe
   (`surl -w ... | head`) faults the pump, later lines are lost silently, and `DisposeAsync`'s `await pump` rethrows
   inside `using (logStreams)`, losing the computed outcome; the process dies with a .NET exception.
9. `Surl.Networking/DatagramDemultiplexer.cs:120-131`: only `SocketException` completes `pendingFlows` with a failure;
   any other non-cancellation exception faults `receiving` unobserved and `AcceptFlowAsync` waits forever (TFTP, DNS, CoAP).
12. `Surl.Core/SurlEventSubscription.cs:70-93`: a filter that throws returns false, so every matching event is lost
   with no note.

## Acceptance criteria

- [ ] `WriteOutPrinter` catches an output `IOException`, writes one warning to stderr (if it can), stops printing and
      lets the run end with its own outcome; a test with a writer that throws shows the outcome kept and no rethrow.
- [ ] `DatagramDemultiplexer` completes `pendingFlows` with an `IOException` carrying the cause for any non-cancellation
      receive failure, so `AcceptFlowAsync` ends; test.
- [ ] A throwing subscription filter is reported once (choose: a `HookFailedEvent` or a warning; document it) and the
      choice is pinned by a test.
- [ ] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for Surl.Console, Surl.Networking.UnitLibrary and
      Surl.Core.UnitLibrary (each measured separately).

## Log

- 2026-12-10: Created by the coordinator from the silent-failure audit (findings 3, 9, 12).
- 2026-12-10: Backlog -> Doing.
