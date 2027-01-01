---
id: BL-3231
title: Stop the WireGuard tunnel tests timing out on a loaded machine
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitTests]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3231 — Stop the WireGuard tunnel tests timing out on a loaded machine

## Goal

`Surl.Extended.Protocol.WireGuard.UnitTests` passes repeatedly on a loaded Windows machine.

## Context

On 2027-01-01, on a 32 GB Windows machine at about 80% CPU, the project passed 136 of 136 on one run and failed 10 to 13 tests at 10 s each on others, run alone. One failing test passes when run by itself. Find what the tests wait on; do not just raise the timeout without knowing why it is hit.

## Acceptance criteria

- [x] The Notes name the cause of the 10 s timeouts.
- [x] The project passes 10 runs in a row while the machine is loaded.

## Notes

Cause: thread-pool starvation from a blocking wait inside MSTest 4.5.3. For a test with `[Timeout]`,
`ThreadOperations.ExecuteWithThreadPool` does `Task.Run(action).Wait(timeout)` on a parallel worker, which is a pool thread, and
the test body then needs another. With 24 workers and a pool minimum of 24, a probe in a failing run showed 24 pool threads
blocked, 25 work items queued, 8 completed and the process's CPU time flat for seven seconds, until the 10 s waits timed out.
A loaded machine makes the pool add threads too slowly to escape. No production code waits synchronously.

Fix, all in the test project:
- `TimedTestThreadPoolReserve.cs` raises the pool's minimum to three threads per processor.
- A second, separate fault: `Sent_ReadWhileAnotherThreadSends_...` spun on the reader while its sender waited in the pool's
  queue, allocating about 9 GB in a failing run. The sender now has its own thread, the reader yields, and the count is 2000.
  This alone did not fix the timeouts (2 of 10 loaded runs still failed with it).

Proof: 32 busy-loop threads in one `pwsh` process (stopped by PID) on 24 logical processors, CPU 79 to 100%. Before: 5 of 5
runs failed 11 to 13 tests. After: 10 of 10 runs passed 136 of 136, in 3 to 5 s each.

Follow-up: BL-3232 (the same hazard in the other test projects).

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. WireGuard unit tests no longer time out on a loaded machine: 10 of 10 loaded runs passed 136 of 136
