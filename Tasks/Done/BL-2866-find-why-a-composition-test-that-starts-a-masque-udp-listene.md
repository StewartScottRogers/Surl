---
id: BL-2866
title: Find why a Composition test that starts a masque UDP listener through the fake listener factory hangs, and fix it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitTests, Application/Surl.Composition.UnitLibrary/ProxyComposition.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2866 — Find why a Composition test that starts a masque UDP listener through the fake listener factory hangs, and fix it

## Goal

A `Surl.Composition` test can start an instance with a `masque://` (UDP, datagram) listen URL through the fake listener factory and stop it again without hanging, and the test BL-2690 had to delete is back.

## Context

BL-2690 (2026-12-11, 42d07ce2d) registered the MASQUE proxy under `masque`. One new Composition test started a `masque` listen URL through the fake listener factory the Composition tests use; the test run hung, so the lane deleted the test and kept another `ProxyComposition` test that covers the same rule (a `masque` listen URL's own port is refused as a relay target). Nobody found why it hung.

Likely places to look: whether the fake listener factory serves datagram listeners at all (a datagram listen URL may fall through to an accept loop that never completes, or to a real `UdpClient`), whether `MasqueProtocolServer` (BL-2850) waits for a QUIC handshake with no deadline on the fake clock, and whether stopping the instance cancels the datagram serve loop. A hang in a test is a defect either in the fake or in production shutdown; say which.

## Acceptance criteria

- [x] The cause is written in this task's Notes, naming the code that waited and what it waited for.
- [x] If the cause is in production code (a serve loop that ignores stop or cancellation), it is fixed, with a test that fails without the fix; if it is in the fake listener factory, the fake serves datagram listen URLs.
- [x] A Composition test starts an instance with a `masque://127.0.0.1:0/` listen URL (with `--self-signed`) through the fake listener factory, asserts what BL-2690's deleted test asserted (the listen URL's own port is refused as a relay target), and stops the instance; it completes in seconds, 20 runs in a row.
- [x] Every library changed measures 100% line and branch with `Measure-CodeQuality.ps1`, CA1502 at most 10.

## Notes

Cause (reproduced, 30 s TimeoutException, no deadlock): the deleted test ran through ProxyCompositionTests.ServeAsync, which after the listeners bind waits `client.Disposed.Task.WaitAsync(30 s)` for a FakeConnection to be accepted and disposed. FakeListenerFactory hands FakeConnections only to connection (TCP) listeners; a `masque` listen URL is a datagram listener, so its AcceptFlowAsync waits until cancelled and the connection is never disposed. So the wait was in the test helper, not the fake factory (it serves datagram listen URLs: DatagramFlows, port reporting) and not production shutdown (stop cancels the serve loop in under a second). Fix is test code only: Start_AMasqueListenerOnPortZero_RefusesItsOwnBoundEndPointOnceItBindsAndStops uses ComposedRuleOnceBoundAsync (waits for bound, then stops), and the helper carries a comment. No production change, so no coverage figures change. 20 runs in a row passed (about 0.8 s each).

Cause (reproduced, 30 s TimeoutException, no deadlock): the deleted test ran through ProxyCompositionTests.ServeAsync, which after the listeners bind waits `client.Disposed.Task.WaitAsync(30 s)` for a FakeConnection to be accepted and disposed. FakeListenerFactory hands FakeConnections only to connection (TCP) listeners; a `masque` listen URL is a datagram listener, so its AcceptFlowAsync waits until cancelled and the connection is never disposed. So the wait was in the test helper, not the fake factory (it serves datagram listen URLs: DatagramFlows, port reporting) and not production shutdown (stop cancels the serve loop in under a second). Fix is test code only: Start_AMasqueListenerOnPortZero_RefusesItsOwnBoundEndPointOnceItBindsAndStops uses ComposedRuleOnceBoundAsync (waits for bound, then stops), and the helper carries a comment. No production change, so no coverage figures change. 20 runs in a row passed (about 0.8 s each).

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. A masque listen URL starts and stops through the fake listener factory; the old hang was the test helper waiting for a TCP connection. Test restored, 20 runs green.
