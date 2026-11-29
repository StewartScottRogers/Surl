---
id: BL-2218
title: Bound the SignalR WebSocket timeout and slow-consumer closes by the one-second write deadline
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2217]
touches: [Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-29
---
# BL-2218 — Bound the SignalR WebSocket timeout and slow-consumer closes by the one-second write deadline

## Goal

A SignalR WebSocket session ended for the handshake timeout, the client timeout, a slow consumer or the stateful-reconnect buffer's bound gives up on its end one second after the violation - including a write queued ahead of the Close that never stops - and closes without an abort, with the exchange-log note; a delay fault holding an invocation stops holding once the end is decided. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2189 re-states NFR-017.

## Context

Split from BL-2194 (timed out at its run's time limit). BL-2217 lands the deadline itself (`SignalRHubSession.EndWriteDeadline`, `SignalRSessionEnd.AtLimit()`/`HasWriteDeadline`, the `endDeadline` parameter of `ISignalRHubTransport.WriteEndAsync`, the WebSocket transport's `CloseAsync`) and the oversize ends; this task marks the remaining limits and covers the writes queued ahead (ADR-0006 section 5 and amendment 3: the deadline runs from the violation on `context.TimeProvider`).

The code is in the stash named `darkfactory BL-2194 20261128-164916` (find N with `git stash list`; it was `stash@{1}` when split). Lanes may not run git checkout or git stash; read hunks with `git diff "stash@{N}^" "stash@{N}" -- <path>` and copy them in with the Edit tool, since BL-2217 has already applied part of each file:

- `Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary/SignalRHubSession.cs`: `StopWorkAsync` and `WaitForWorkAsync` in place of the three stop lines in `RunAsync`, `.AtLimit()` on the slow-consumer (`a broadcast would have left more than ...`), handshake-timeout, client-timeout and reconnect-buffer ends, and `ApplyAsync(invocation, token)`.
- `SignalRInvocationFaults.cs` and `SignalRInvocationFaultsTests.cs` (take whole: `git diff "stash@{N}^" "stash@{N}" -- <path> | git apply`): `ApplyAsync`'s `connectionEnding` token, so a delay rule's hold ends when the end is decided.
- `Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests/SignalRHubSessionTests.CloseDeadline.cs`: the tests BL-2217 left out, read with `git show "stash@{N}^3:Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests/SignalRHubSessionTests.CloseDeadline.cs"` - `RunAsync_NoHandshakeAndWriteNeverCompletes_...`, `RunAsync_ClientTimeoutAndWriteNeverCompletes_...`, `RunAsync_SlowConsumerWithAStalledWriteQueuedAhead_...` (both rows), `RunAsync_ReconnectBufferPastItsBoundAndCompletionNeverCompletes_...`, `RunAsync_ClientTimeoutWhileADelayFaultHoldsAnInvocation_...`, `RunAsync_ASecondEndDecided_...`, and the helper `SendBroadcastsPastTheUnsentCap`.
- `Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary/CLAUDE.md` (take whole with `git apply`): the write-deadline bullet and the delay rule's new limit.

The run never built or ran these tests: build, run them, and fix what fails. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [x] Tests show an end one second after the violation on a fake `TimeProvider`, not before, without aborting the connection and with the deadline note, for the handshake timeout, the client timeout and the slow consumer, the last with the stalled write queued ahead of the close (both when that write gives up on cancellation and when it never completes).
- [x] A test shows the reconnect buffer's bound ends at the deadline when the completion of writes never completes, and one that a second end decided keeps the first and its deadline.
- [x] A test shows a client timeout during a delay fault's hold ends the hold and writes the timeout Close without the deadline note.
- [x] `Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary/CLAUDE.md` describes the write deadline as the code now has it.
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Reused the BL-2194 stash (`stash@{1}`, identified with `git log -1 stash@{1}`; no `git stash` command run). BL-2217's tests that the stash did not have are kept.
- Changed from the stash after review: only a transport whose new `ISignalRHubTransport.AppliesEndWriteDeadline` is true (WebSocket) lets the session leave a stalled queued write behind. The stash did so over every transport, which over Server-Sent Events would have written the hub Close over the pending write. Server-Sent Events and Long Polling behave as before; BL-2225 carries a note.
- Also from the review: the WebSocket transport writes nothing once the deadline has passed (so writes never overlap, whatever the connection does with a cancelled token), and a session that left work behind takes no further broadcast.
- No ADR: ADR-0006 section 5 and amendment 3 already decide the behaviour.
- Verified 2026-11-29: `dotnet build -warnaserror` clean, `dotnet format --verify-no-changes` clean, fast tests 30961 passed and 3 skipped; SignalR library 555 tests, 100% line and branch coverage, no failing member.
- Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Log

- 2026-11-28: Created.
- 2026-11-28: Split from BL-2194 after its run timed out; reuses its stash.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. SignalR WebSocket handshake-timeout, client-timeout, slow-consumer and reconnect-buffer ends give up one second after the violation, stalled queued writes included
