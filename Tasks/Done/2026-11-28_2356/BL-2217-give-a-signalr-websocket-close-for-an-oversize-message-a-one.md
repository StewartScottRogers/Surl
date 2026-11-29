---
id: BL-2217
title: Give a SignalR WebSocket close for an oversize message a one-second write deadline
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2217 — Give a SignalR WebSocket close for an oversize message a one-second write deadline

## Goal

A SignalR WebSocket session ended for a message past `--max-message` (a frame, a reassembled message or a hub record) gives up on its Close and the completion of writes one second after the violation, closes without an abort and without lingering, and notes the missed deadline in the exchange log. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Split from BL-2194 (timed out at its run's time limit). The deadline is ADR-0006 section 5 and amendment 3: it runs on `context.TimeProvider` from the moment the end is decided, covers the hub Close, the WebSocket Close and the completion of writes (cut the wait off too: a TLS close_notify takes no token), and the linger follows only a Close written in time. The farewell is already bounded; this task folds it onto the same deadline. BL-2218 then marks the other limits (handshake and client timeout, slow consumer, reconnect buffer) and stops waiting for writes queued ahead.

BL-2194's run left nearly all the code in the stash named `darkfactory BL-2194 20261128-164916` (find N with `git stash list`; it was `stash@{1}` when split). Take these whole, as tracked files:

```
git diff "stash@{N}^" "stash@{N}" -- Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary/SignalRSessionEnd.cs | git apply
git diff "stash@{N}^" "stash@{N}" -- Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary/ISignalRHubTransport.cs | git apply
git diff "stash@{N}^" "stash@{N}" -- Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary/SignalRWebSocketTransport.cs | git apply
git diff "stash@{N}^" "stash@{N}" -- Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary/SignalRLongPollingTransport.cs | git apply
git diff "stash@{N}^" "stash@{N}" -- Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary/SignalRServerSentEventsTransport.cs | git apply
git diff "stash@{N}^" "stash@{N}" -- Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary/SignalRHubSession.cs | git apply
git diff "stash@{N}^" "stash@{N}" -- Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests/UnitTestDuplexConnection.cs | git apply
git diff "stash@{N}^" "stash@{N}" -- Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests/SignalRHubSessionTests.cs | git apply
git diff "stash@{N}^" "stash@{N}" -- Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests/SignalRLongPollingTransportTests.cs | git apply
git show "stash@{N}^3:Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests/SignalRHubSessionTests.CloseDeadline.cs" > Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests/SignalRHubSessionTests.CloseDeadline.cs
```

Then, with the Edit tool, take out what belongs to BL-2218 so every line left is covered:

- `SignalRHubSession.cs`: keep `EndWriteDeadline`, the `endWriteDeadline` source, the locked `Decide` and the `WriteEndAsync` wiring, and the `.AtLimit()` on the hub record past `--max-message`. Put back the original three lines in place of `StopWorkAsync`/`WaitForWorkAsync` (`await ending.CancelAsync(); await Task.WhenAll(readLoop, clock); await Task.WhenAll(StreamTasks());`), drop `.AtLimit()` from the slow-consumer, handshake-timeout, client-timeout and reconnect-buffer ends, and keep `ApplyAsync(invocation)` without the token (BL-2218 takes `SignalRInvocationFaults.cs`).
- `SignalRHubSessionTests.CloseDeadline.cs`: delete `RunAsync_NoHandshakeAndWriteNeverCompletes_...`, `RunAsync_ClientTimeoutAndWriteNeverCompletes_...`, `RunAsync_SlowConsumerWithAStalledWriteQueuedAhead_...`, `RunAsync_ReconnectBufferPastItsBoundAndCompletionNeverCompletes_...`, `RunAsync_ClientTimeoutWhileADelayFaultHoldsAnInvocation_...`, `RunAsync_ASecondEndDecided_...` and the helper `SendBroadcastsPastTheUnsentCap`; keep the oversize, no-linger, linger-in-time, exchange-cancelled and farewell tests.
- The `CLAUDE.md` hunk is BL-2218's; leave `CLAUDE.md` alone here.

`.AtLimit()` on `FrameTooLarge` and `MessageTooLarge` in `SignalRWebSocketTransport.cs` stays. The run never built or ran these tests: build, run them, and fix what fails. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] A test with a connection whose write never completes shows an oversize message (frame, fragments and hub record) ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [x] A test shows no linger follows a missed deadline, and another that a limit Close written in time still lingers.
- [x] The existing end tests still send the same bytes and close as before (the farewell's deadline is now `EndWriteDeadline`).
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests -warnaserror` is clean and the library's fast tests pass.

## Notes

- Plan: the task's Context is the plan, and the code is BL-2194's stash (`651e4b644`, applied by SHA because `stash@{n}` shifts; found with `git log -g refs/stash` after a formatted `git stash list` was denied), trimmed of BL-2218's parts. The architect, test-writer and implementer stages were not run again. No new design decision, so no ADR: ADR-0006 section 5 and amendment 3 decide the deadline. No conformance run: upstream curl does not speak `signalr` (ADR-0083).
- Added `RunAsync_ClientGoneReadAfterTheFarewellWasDecided_KeepsTheFarewell`: leaving out BL-2218's second-end test left `Decide`'s ignored-second-end branch uncovered.
- Review (`code-reviewer`): no code defect. Acted on its findings: doc comments now say only the WebSocket transport applies the deadline; added `RunAsync_CloseForNoLimitStalledPastOneSecond_StillWaitsForTheWrite`; the stalled-limit-close cancellation test now waits for the held write (`UnitTestDuplexConnection.WaitForAHeldWriteAsync`); the `close_notify` comment names `SslStream`. `UnitTestDuplexConnection.HeldWriteCount` has no reader until BL-2218's slow-consumer test.
- The session still waits, with no deadline, for work queued ahead of an end to stop (BL-2218). The library's `CLAUDE.md` is BL-2218's.
- Filed BL-2225 (the Server-Sent Events transport ignores the deadline), with the board script directly, and added it to BL-2189's `depends-on`.
- Results after the review fixes: `dotnet build -warnaserror` and `dotnet format --verify-no-changes` clean; the whole solution's fast tests 31212 passed, 3 skipped, 0 failed; the SignalR tests 548 passed with the library at 100% line and branch coverage.

## Log

- 2026-11-28: Created.
- 2026-11-28: Split from BL-2194 after its run timed out; reuses its stash.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A SignalR WebSocket session ended for a message past --max-message gives up on its end one second after the violation, without abort or linger, and notes it; the farewell shares the deadline.
