---
id: BL-2420
title: Make the SignalR HUB-Errors rows say what their tests assert
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.SignalR.UnitTests, Documentation/Conformance/Extended/SignalR.md]
requirement: none
created: 2026-12-05
completed: 2026-12-06
---
# BL-2420 — Make the SignalR HUB-Errors rows say what their tests assert

## Goal

SignalR HUB-Errors-1 and HUB-Errors-2 claim only what their cited tests assert.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure.

1. **HUB-Errors-2** says "streamed items already sent stand"; `SignalRHubSessionTests.cs:137-148` and the type-4 `Fail` data row assert only the Completion error, and `Fail` streams nothing. If a hub method can fail after streaming items, add a test; if none can, drop the clause.
2. **HUB-Errors-1** lists protocol errors (missing or wrongly typed member, unknown `type`, Completion with both `result` and `error`) that the cited session tests do not send; `HubMessageJsonReaderTests.TryRead_ProtocolError_IsRefused` (data rows `HubMessageJsonReaderTests.cs:135-164`) refuses them. Cite it, and keep the row's `1002` Close claim tied to the session tests that assert it.

## Acceptance criteria

- [x] HUB-Errors-2 either cites a passing test of items streamed before a failure or no longer makes that claim.
- [x] HUB-Errors-1 cites `HubMessageJsonReaderTests.TryRead_ProtocolError_IsRefused`.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-06: Doing -> Done. SignalR HUB-Errors-1 cites the JSON reader protocol-error test; HUB-Errors-2 drops the streamed-items clause no hub method can exercise
