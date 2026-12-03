---
id: BL-2345
title: Make the HTTP/3 shutdown closing-state test wait for the close before asserting its code
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2345 — Make the HTTP/3 shutdown closing-state test wait for the close before asserting its code

## Goal

`Http3ProtocolServerTests.ServeAsync_ShutdownWithAClientConnected_EndsWithoutTheClockPassingTheClosingState` passes on every run, in a full `dotnet test` as well as alone.

## Context

`Protocols/Http/Surl.Protocol.Http.UnitTests/Http3ProtocolServerTests.cs:316` (added by BL-2312)
failed once in a full `dotnet test` on 2026-12-03 with `Assert.AreEqual` expected `CloseCode`
`0x100`, actual `null`, and passed 5 of 5 runs alone. The test cancels `client.Shutdown`, waits
until `client.Serving!.IsCompleted`, awaits it, then asserts `client.CloseCode`. Likely cause, to
confirm: the server has sent its `CONNECTION_CLOSE` and finished serving before the test client
(`Http3TestClient.cs`) has read and decoded that datagram, so under load `CloseCode` is still
unset. The sibling `ServeAsync_LimitCancellationNotShutdown_...` waits with
`client.UntilAsync(() => client.HasClosed(), Token)` first; the fix is probably the same wait, but
if the cause is instead that the server sometimes ends without sending `CONNECTION_CLOSE` on
shutdown, that is a production defect in `Http3ProtocolServer` (ADR-0196): fix it there, with a test,
which is why `touches` names the library.

Stand-in: a stand-in test stopping Surl with an HTTP/3 client attached must see the close the same
way every time; if the cause is in production code, say so in the Notes.

## Acceptance criteria

- [x] The Notes name the cause with evidence (which side lacks the close, and why the order varies).
- [x] The test waits for the observable it asserts (e.g. `client.HasClosed()`) with no sleep and no timing assumption, and still proves the exchange ended without the clock passing the closing state.
- [x] The test passes 50 runs in a row: `dotnet test Protocols/Http/Surl.Protocol.Http.UnitTests --filter "FullyQualifiedName~ServeAsync_ShutdownWithAClientConnected"` repeated (the loop used is in the Notes), and once inside a full `dotnet test Protocols/Http/Surl.Protocol.Http.UnitTests`.
- [x] If production code changed: `dotnet build Protocols/Http/Surl.Protocol.Http.UnitLibrary -warnaserror` is clean with 100% line and branch coverage, complexity at most 10, CRAP at most 30.

## Notes

- Pipeline: the `/feature` stages were not delegated; a three-line test fix was made directly in the lane, then `/verify` was run. Why: the cause was confirmed by reading and reproducing, and subagents would only add cost.
- Cause: a race in the test client's intake, not in production code. `Http3TestQuicClient.UntilAsync` reads the sent datagrams (`TakeSent`) and then evaluates the condition. The server can send `CONNECTION_CLOSE` and finish `Serving` between those two steps, so the condition `Serving.IsCompleted` held while the client had not read the close, and `CloseCode` was `null`. How far the server has got when the check runs depends on thread-pool scheduling, hence the failure only under a full `dotnet test`.
- The server always sends the close before it can finish: `QuicApplicationConnection.CloseAsync` sends under the connection's lock, and `QuicDatagramFlowLoop` takes that lock to see the connection closed before it returns.
- Evidence: a temporary edit of the unchanged test cancelled `Shutdown` inside the `UntilAsync` condition and waited there for `Serving` to complete, forcing that order. It failed with expected 256, actual null. The edit was then removed.
- Fix: the test waits for `client.HasClosed()` (here, only the received `CONNECTION_CLOSE`, since this client records no application connection), then for `Serving`. The clock is never moved, so completion still proves shutdown ended the closing state.
- 50-run loop (Git Bash), after `dotnet build $P`, with `P=Protocols/Http/Surl.Protocol.Http.UnitTests`: `for i in $(seq 1 50); do dotnet test $P --no-build --filter "FullyQualifiedName~ServeAsync_ShutdownWithAClientConnected"; done` gave pass=50 fail=0. The whole project: 863 passed. Full fast tests: 83 assemblies, 31913 passed, 3 skipped, 0 failed; build 0 warnings; format clean.
- No production code changed, so the coverage criterion does not apply.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. The HTTP/3 shutdown closing-state test waits for the close before asserting its code; 50 of 50 runs pass.
